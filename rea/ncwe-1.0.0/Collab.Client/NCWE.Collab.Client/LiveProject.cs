using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Net.WebSockets;
using System.Text.Json;
using System.Threading;
using System.Threading.Channels;
using System.Threading.Tasks;
using NCWE.Core;

namespace NCWE.Collab.Client;

public sealed class LiveProject : IAsyncDisposable
{
	private sealed class PendingOp(string id, ProjectDelta delta, string name)
	{
		public string Id { get; } = id;

		public ProjectDelta Delta { get; } = delta;

		public string Name { get; } = name;

		public bool Sent { get; set; }
	}

	private const int OpPieceBytes = 409600;

	private static readonly int[] Backoff = new int[6] { 500, 1000, 2000, 5000, 10000, 15000 };

	private readonly CollabClient _client;

	private readonly IProjectPackager _packager;

	private readonly Action<Action> _post;

	private readonly Func<ProjectData, EditorDocument> _rebuild;

	private readonly CancellationTokenSource _stop = new CancellationTokenSource();

	private readonly Channel<ClientMessage> _outgoing = Channel.CreateUnbounded<ClientMessage>(new UnboundedChannelOptions
	{
		SingleReader = true
	});

	private readonly List<PendingOp> _pending = new List<PendingOp>();

	private readonly List<OpApplied> _held = new List<OpApplied>();

	private readonly Dictionary<string, ParticipantInfo> _participants = new Dictionary<string, ParticipantInfo>(StringComparer.Ordinal);

	private readonly Dictionary<string, JsonElement> _presence = new Dictionary<string, JsonElement>(StringComparer.Ordinal);

	private readonly Dictionary<string, LockInfo> _locks = new Dictionary<string, LockInfo>(StringComparer.Ordinal);

	private readonly List<ChatPosted> _chat = new List<ChatPosted>();

	private HashSet<string> _wantedLocks = new HashSet<string>(StringComparer.Ordinal);

	private EditorDocument _document;

	private long _seq;

	private bool _replaying = true;

	private bool _resyncing;

	private bool _snapshotWanted;

	private bool _uploadingSnapshot;

	private bool _replayDoneDuringResync;

	private string? _lastPresence;

	private long _lastPresenceAt;

	private Task? _receiver;

	private int _opCounter;

	private static readonly HashSet<int> Final = new HashSet<int> { 4001, 4002, 4003, 4004, 4005, 4010 };

	public CollabClient Client => _client;

	public SessionInfo Session { get; private set; }

	public string Code => Session.Id;

	public ParticipantInfo? You { get; private set; }

	public string Role => You?.Role ?? Session.YourRole;

	public bool IsOwner => Role == "owner";

	public bool CanEdit => SessionRoles.CanEdit(Role);

	public LiveState State { get; private set; }

	public string? EndReason { get; private set; }

	public long Seq => Interlocked.Read(in _seq);

	public int PendingEdits => _pending.Count;

	public Guid? WorldId => Session.ProjectId;

	public bool IsSnapshotKeeper => ShouldSnapshot();

	public EditorDocument Document => _document;

	public IReadOnlyCollection<ParticipantInfo> Participants => _participants.Values;

	public IReadOnlyDictionary<string, JsonElement> Presence => _presence;

	public IReadOnlyDictionary<string, LockInfo> Locks => _locks;

	public IReadOnlyList<ChatPosted> Chat => _chat;

	public event Action? Changed;

	public event Action<ChatPosted>? ChatReceived;

	public event Action<string>? Notice;

	public event Action<EditorDocument>? DocumentReplaced;

	public event Action<ProjectDelta>? RemoteEdit;

	public event Action<ProjectDelta>? LocalEdit;

	public event Action<SnapshotInfo>? SnapshotPublished;

	private LiveProject(CollabClient client, SessionInfo session, IProjectPackager packager, Action<Action> post, Func<ProjectData, EditorDocument> rebuild, EditorDocument document)
	{
		_client = client;
		_packager = packager;
		_post = post;
		_rebuild = rebuild;
		_document = document;
		Session = session;
	}

	public static async Task<LiveProject> HostAsync(CollabClient client, CreateSessionRequest request, EditorDocument document, IProjectPackager packager, Action<Action> post, Func<ProjectData, EditorDocument> rebuild, CancellationToken cancellation = default(CancellationToken))
	{
		SessionInfo session = await client.CreateSessionAsync(request, cancellation).ConfigureAwait(continueOnCapturedContext: false);
		if ((object)session.Snapshot == null)
		{
			SnapshotInfo snapshot = await client.UploadSnapshotAsync(session.Id, packager.Pack(document.Project), 0L, packager.ContentType, cancellation).ConfigureAwait(continueOnCapturedContext: false);
			session = session with
			{
				Snapshot = snapshot
			};
		}
		LiveProject live = new LiveProject(client, session, packager, post, rebuild, document);
		TaskCompletionSource started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		post(() =>
		{
			try
			{
				live.Start(0L);
				started.SetResult();
			}
			catch (Exception exception)
			{
				started.SetException(exception);
			}
		});
		await started.Task.ConfigureAwait(continueOnCapturedContext: false);
		return live;
	}

	public static async Task<(LiveProject Live, ProjectData Project, long BaseSeq)> JoinAsync(CollabClient client, string code, string password, IProjectPackager packager, Action<Action> post, Func<ProjectData, EditorDocument> rebuild, CancellationToken cancellation = default(CancellationToken))
	{
		return await EnterAsync(client, await client.JoinSessionAsync(code, password, cancellation).ConfigureAwait(continueOnCapturedContext: false), packager, post, rebuild, cancellation).ConfigureAwait(continueOnCapturedContext: false);
	}

	public static async Task<(LiveProject Live, ProjectData Project, long BaseSeq)> EnterAsync(CollabClient client, SessionInfo session, IProjectPackager packager, Action<Action> post, Func<ProjectData, EditorDocument> rebuild, CancellationToken cancellation = default(CancellationToken))
	{
		long item = 0L;
		ProjectData item4;
		if ((object)session.Snapshot != null)
		{
			(SnapshotInfo, byte[]) tuple = await client.DownloadSnapshotAsync(session.Id, cancellation).ConfigureAwait(continueOnCapturedContext: false);
			SnapshotInfo item2 = tuple.Item1;
			byte[] item3 = tuple.Item2;
			item4 = packager.Unpack(item3);
			item = item2.Seq;
		}
		else
		{
			item4 = ProjectData.Create(session.Name);
		}
		return (Live: new LiveProject(client, session, packager, post, rebuild, null), Project: item4, BaseSeq: item);
	}

	public void Start(EditorDocument document, long baseSeq)
	{
		_document = document;
		Start(baseSeq);
	}

	private void Start(long baseSeq)
	{
		Interlocked.Exchange(ref _seq, baseSeq);
		Attach(_document);
		_receiver = Task.Run(() => RunAsync(_stop.Token));
	}

	private void Attach(EditorDocument document)
	{
		document.Edited += OnEdited;
		document.ReadOnly = !CanEdit;
	}

	private void Detach(EditorDocument document)
	{
		document.Edited -= OnEdited;
		document.ReadOnly = false;
	}

	private async Task RunAsync(CancellationToken stop)
	{
		int attempt = 0;
		while (!stop.IsCancellationRequested)
		{
			CollabLiveConnection live = null;
			try
			{
				_ = 2;
				try
				{
					live = await _client.ConnectAsync(Code, Seq, "NCWE Studio", stop).ConfigureAwait(continueOnCapturedContext: false);
					attempt = 0;
					using (CancellationTokenSource sending = CancellationTokenSource.CreateLinkedTokenSource(stop))
					{
						Task sender = SendLoopAsync(live, sending.Token);
						while (true)
						{
							ServerMessage message = await live.ReceiveAsync(stop).ConfigureAwait(continueOnCapturedContext: false);
							if ((object)message == null)
							{
								break;
							}
							_post(() =>
							{
								Handle(message);
							});
						}
						sending.Cancel();
						try
						{
							await sender.ConfigureAwait(continueOnCapturedContext: false);
						}
						catch (OperationCanceledException)
						{
						}
						int code = ((int?)live.CloseStatus).GetValueOrDefault();
						if (Final.Contains(code))
						{
							string reason = live.CloseDescription ?? "The connection ended.";
							_post(() =>
							{
								string reason2 = code switch
								{
									4003 => reason, 
									4004 => "The session was closed.", 
									4005 => "This session was opened again elsewhere with your account.", 
									4010 => "Your Open//77 session ended: sign in again.", 
									4002 => "You are no longer a member of this session.", 
									_ => reason, 
								};
								End(reason2);
							});
							break;
						}
					}
					continue;
				}
				catch (OperationCanceledException) when (stop.IsCancellationRequested)
				{
				}
				catch (Exception ex3) when ((ex3 is WebSocketException || ex3 is HttpRequestException || ex3 is IOException || ex3 is CollabApiException || ex3 is InvalidOperationException) ? true : false)
				{
					CollabApiException refused = ex3 as CollabApiException;
					bool flag;
					if (refused != null)
					{
						int status = refused.Status;
						if (status == 401 || (uint)(status - 403) <= 1u)
						{
							flag = true;
							goto IL_0427;
						}
					}
					flag = false;
					goto IL_0427;
					IL_0427:
					if (flag)
					{
						_post(() =>
						{
							End((refused.Status == 404) ? "The session no longer exists." : refused.Message);
						});
						goto end_IL_03d6;
					}
					continue;
					end_IL_03d6:;
				}
				break;
			}
			finally
			{
				if (live != null)
				{
					await live.DisposeAsync().ConfigureAwait(continueOnCapturedContext: false);
				}
			}
			if (stop.IsCancellationRequested)
			{
				break;
			}
			_post(() =>
			{
				if (State != LiveState.Ended)
				{
					State = LiveState.Reconnecting;
					_replaying = true;
					foreach (PendingOp item in _pending)
					{
						item.Sent = false;
					}
					Changed?.Invoke();
				}
			});
			try
			{
				await Task.Delay(Backoff[Math.Min(attempt++, Backoff.Length - 1)], stop).ConfigureAwait(continueOnCapturedContext: false);
			}
			catch (OperationCanceledException)
			{
				break;
			}
		}
	}

	private async Task SendLoopAsync(CollabLiveConnection live, CancellationToken cancellation)
	{
		_ = 2;
		try
		{
			await foreach (ClientMessage item in _outgoing.Reader.ReadAllAsync(cancellation).ConfigureAwait(continueOnCapturedContext: false))
			{
				await live.SendAsync(item, cancellation).ConfigureAwait(continueOnCapturedContext: false);
			}
		}
		catch (Exception ex) when ((ex is WebSocketException || ex is IOException || ex is ObjectDisposedException) ? true : false)
		{
		}
	}

	private void Send(ClientMessage message)
	{
		LiveState state = State;
		if ((uint)state <= 2u)
		{
			_outgoing.Writer.TryWrite(message);
		}
	}

	private void Handle(ServerMessage message)
	{
		if (State == LiveState.Ended)
		{
			return;
		}
		if (!(message is Welcome welcome))
		{
			if (!(message is ReplayDone))
			{
				if (!(message is OpApplied opApplied))
				{
					if (!(message is OpRejected rejected))
					{
						if (!(message is ParticipantJoined participantJoined))
						{
							if (!(message is ParticipantLeft participantLeft))
							{
								if (!(message is PresenceChanged presenceChanged))
								{
									if (!(message is LocksChanged locksChanged))
									{
										if (!(message is LockResult lockResult))
										{
											if (!(message is ChatPosted chatPosted))
											{
												if (!(message is RoleChanged role))
												{
													if (!(message is SessionUpdated sessionUpdated))
													{
														if (!(message is SnapshotAvailable snapshotAvailable))
														{
															if (!(message is SnapshotRequested))
															{
																if (!(message is ResyncRequired resyncRequired))
																{
																	if (!(message is Kicked kicked))
																	{
																		if (!(message is SessionClosed sessionClosed))
																		{
																			if (message is LiveError liveError && liveError.Code != "rate_limited")
																			{
																				Notice?.Invoke(liveError.Message);
																			}
																		}
																		else
																		{
																			End((sessionClosed.Reason == "idle") ? "The session closed after a long idle time." : "The owner closed the session.");
																		}
																	}
																	else
																	{
																		string reason2;
																		if (!kicked.Banned)
																		{
																			string reason = kicked.Reason;
																			reason2 = "You were removed from the session" + ((reason != null) ? (": " + reason) : ".");
																		}
																		else
																		{
																			string reason3 = kicked.Reason;
																			reason2 = "You were banned from the session" + ((reason3 != null) ? (": " + reason3) : ".");
																		}
																		End(reason2);
																	}
																}
																else
																{
																	ResyncAsync(resyncRequired.Base);
																}
															}
															else if (ShouldSnapshot())
															{
																_snapshotWanted = true;
																TryUploadSnapshot();
															}
														}
														else
														{
															Session = Session with
															{
																Snapshot = snapshotAvailable.Snapshot
															};
															SnapshotPublished?.Invoke(snapshotAvailable.Snapshot);
														}
													}
													else
													{
														Session = sessionUpdated.Session;
													}
												}
												else
												{
													OnRoleChanged(role);
												}
											}
											else
											{
												_chat.Add(chatPosted);
												if (_chat.Count > 500)
												{
													_chat.RemoveRange(0, _chat.Count - 500);
												}
												ChatReceived?.Invoke(chatPosted);
											}
										}
										else if (lockResult.Denied.Count > 0)
										{
											LockInfo lockInfo = lockResult.Denied.FirstOrDefault((LockInfo d) =>
											{
												Guid accountId = d.AccountId;
												Guid? guid = You?.AccountId;
												return accountId != guid;
											});
											if ((object)lockInfo != null)
											{
												Notice?.Invoke(NameOf(lockInfo.AccountId) + " is editing " + ((lockResult.Denied.Count == 1) ? "this object" : $"{lockResult.Denied.Count} of the selected objects") + ".");
											}
										}
									}
									else
									{
										foreach (string item in locksChanged.Released)
										{
											_locks.Remove(item);
										}
										foreach (LockInfo item2 in locksChanged.Acquired)
										{
											_locks[item2.Id] = item2;
										}
									}
								}
								else
								{
									_presence[presenceChanged.ParticipantId] = presenceChanged.Data;
								}
							}
							else
							{
								if (_participants.Remove(participantLeft.ParticipantId, out ParticipantInfo value) && participantLeft.Reason != "replaced")
								{
									Action<string> action = Notice;
									if (action != null)
									{
										string reason4 = participantLeft.Reason;
										string obj;
										if (reason4 == "kicked")
										{
											obj = value.DisplayName + " was removed.";
										}
										else
										{
											obj = ((!(reason4 == "banned")) ? (value.DisplayName + " left.") : (value.DisplayName + " was banned."));
										}
										action(obj);
									}
								}
								_presence.Remove(participantLeft.ParticipantId);
							}
						}
						else
						{
							_participants[participantJoined.Participant.ParticipantId] = participantJoined.Participant;
							Notice?.Invoke(participantJoined.Participant.DisplayName + " joined.");
						}
					}
					else
					{
						OnRejected(rejected);
					}
				}
				else if (_resyncing)
				{
					_held.Add(opApplied);
				}
				else
				{
					Apply(opApplied);
				}
			}
			else
			{
				OnReplayDone();
			}
		}
		else
		{
			OnWelcome(welcome);
		}
		Changed?.Invoke();
	}

	private string NameOf(Guid account)
	{
		return _participants.Values.FirstOrDefault((ParticipantInfo p) => p.AccountId == account)?.DisplayName ?? "Someone";
	}

	private void OnWelcome(Welcome welcome)
	{
		Session = welcome.Session;
		You = welcome.You;
		_participants.Clear();
		foreach (ParticipantInfo participant in welcome.Participants)
		{
			_participants[participant.ParticipantId] = participant;
		}
		_presence.Clear();
		foreach (PresenceState item in welcome.Presence)
		{
			_presence[item.ParticipantId] = item.Data;
		}
		_locks.Clear();
		foreach (LockInfo @lock in welcome.Locks)
		{
			_locks[@lock.Id] = @lock;
		}
		_document.ReadOnly = !CanEdit;
		_replaying = true;
		State = LiveState.Live;
		if (welcome.ReplayFrom != Seq)
		{
			SnapshotInfo snapshotInfo = welcome.Base;
			if ((object)snapshotInfo != null)
			{
				ResyncAsync(snapshotInfo, replayFollows: true);
			}
		}
	}

	private void OnReplayDone()
	{
		if (_resyncing)
		{
			_replayDoneDuringResync = true;
			return;
		}
		_replaying = false;
		foreach (PendingOp item in _pending.Where((PendingOp p) => !p.Sent))
		{
			SendOp(item);
		}
		if (_wantedLocks.Count > 0)
		{
			Send(new AcquireLocks("relock", _wantedLocks.ToArray()));
		}
		if (_lastPresence != null)
		{
			Send(new UpdatePresence(JsonDocument.Parse(_lastPresence).RootElement.Clone()));
		}
		TryUploadSnapshot();
	}

	private void Apply(OpApplied op)
	{
		long seq = Seq;
		if (op.Seq <= seq)
		{
			return;
		}
		if (op.Seq != seq + 1)
		{
			Send(new RequestResync(seq));
			return;
		}
		ParticipantInfo you = You;
		int num = (((object)you != null && op.AccountId == you.AccountId) ? _pending.FindIndex((PendingOp p) => p.Id == op.ClientOpId) : (-1));
		if (num >= 0)
		{
			_pending.RemoveAt(num);
		}
		else
		{
			ProjectDelta projectDelta = ReadDelta(op.Ops);
			if ((object)projectDelta != null)
			{
				ProjectDelta projectDelta2 = ((_pending.Count == 0) ? projectDelta : projectDelta.Except(_pending.Select((PendingOp p) => p.Delta)));
				try
				{
					_document.ApplyExternal(projectDelta2);
					RemoteEdit?.Invoke(projectDelta2);
				}
				catch (Exception ex) when ((ex is InvalidDataException || ex is InvalidOperationException || ex is ArgumentException) ? true : false)
				{
					Notice?.Invoke("An edit from the session could not be applied: reloading the session's project.");
					ResyncAsync(Session.Snapshot);
				}
			}
		}
		Interlocked.Exchange(ref _seq, op.Seq);
		if (_pending.Count == 0)
		{
			TryUploadSnapshot();
		}
	}

	private static ProjectDelta? ReadDelta(JsonElement ops)
	{
		try
		{
			if (ops.ValueKind != JsonValueKind.Object || !ops.TryGetProperty("delta", out var value))
			{
				return null;
			}
			return ProjectDelta.FromJson(value);
		}
		catch (JsonException)
		{
			return null;
		}
	}

	private void OnRejected(OpRejected rejected)
	{
		int num = _pending.FindIndex((PendingOp p) => p.Id == rejected.ClientOpId);
		if (num < 0)
		{
			return;
		}
		PendingOp op = _pending[num];
		if (rejected.Code == "rate_limited")
		{
			op.Sent = false;
			Task.Delay(1000).ContinueWith((Task _) =>
			{
				_post(() =>
				{
					if (!op.Sent && _pending.Contains(op) && !_replaying)
					{
						SendOp(op);
					}
				});
			}, TaskScheduler.Default);
		}
		else
		{
			Notice?.Invoke("Your last edit was refused by the session: " + rejected.Message);
			ResyncAsync(Session.Snapshot);
		}
	}

	private void OnRoleChanged(RoleChanged role)
	{
		KeyValuePair<string, ParticipantInfo>[] array = _participants.ToArray();
		for (int i = 0; i < array.Length; i++)
		{
			var (key, participantInfo2) = array[i];
			if (participantInfo2.AccountId == role.AccountId)
			{
				_participants[key] = participantInfo2 with
				{
					Role = role.Role
				};
			}
		}
		ParticipantInfo you = You;
		if ((object)you == null || !(you.AccountId == role.AccountId))
		{
			return;
		}
		You = you with
		{
			Role = role.Role
		};
		_document.ReadOnly = !CanEdit;
		Action<string> action = Notice;
		if (action != null)
		{
			string role2 = role.Role;
			string obj;
			if (role2 == "owner")
			{
				obj = "You now own the session.";
			}
			else
			{
				obj = ((!(role2 == "editor")) ? "You are a viewer now: you can watch and chat." : "You can edit the session now.");
			}
			action(obj);
		}
	}

	private async Task ResyncAsync(SnapshotInfo? snapshot, bool replayFollows = false)
	{
		if (_resyncing)
		{
			return;
		}
		_resyncing = true;
		Exception ex2 = default;
		try
		{
			ProjectData project;
			long baseSeq;
			if ((object)snapshot == null)
			{
				project = ProjectData.Create(Session.Name);
				baseSeq = 0L;
			}
			else
			{
				(SnapshotInfo, byte[]) tuple = await _client.DownloadSnapshotAsync(Code, _stop.Token).ConfigureAwait(continueOnCapturedContext: false);
				SnapshotInfo item = tuple.Item1;
				byte[] item2 = tuple.Item2;
				project = _packager.Unpack(item2);
				baseSeq = item.Seq;
			}
			TaskCompletionSource done = new TaskCompletionSource();
			_post(() =>
			{
				try
				{
					Detach(_document);
					_document = _rebuild(project);
					Attach(_document);
					_pending.Clear();
					Interlocked.Exchange(ref _seq, baseSeq);
					DocumentReplaced?.Invoke(_document);
					List<OpApplied> list = (from o in _held
						where o.Seq > baseSeq
						orderby o.Seq
						select o).ToList();
					_held.Clear();
					_resyncing = false;
					foreach (OpApplied item3 in list)
					{
						Apply(item3);
					}
					if (!replayFollows)
					{
						Send(new RequestResync(Seq));
					}
					if (_replayDoneDuringResync)
					{
						_replayDoneDuringResync = false;
						OnReplayDone();
					}
					Changed?.Invoke();
				}
				finally
				{
					done.TrySetResult();
				}
			});
			await done.Task.ConfigureAwait(continueOnCapturedContext: false);
		}
		catch (Exception ex) when (((Func<bool>)delegate
		{
			// Could not convert BlockContainer to single expression
			ex2 = ex;
			return (ex2 is CollabApiException || ex2 is HttpRequestException || ex2 is InvalidDataException || ex2 is JsonException || ex2 is IOException) ? true : false;
		}).Invoke())
		{
			_post(() =>
			{
				_resyncing = false;
				End("The session's project could not be loaded: " + ex2.Message);
			});
		}
		catch (OperationCanceledException)
		{
			_post(() =>
			{
				_resyncing = false;
			});
		}
	}

	private void OnEdited(ProjectData before, ProjectData after, string name)
	{
		if (State == LiveState.Ended)
		{
			return;
		}
		ProjectDelta projectDelta = ProjectDelta.Between(before, after);
		if (projectDelta.IsEmpty)
		{
			return;
		}
		foreach (ProjectDelta item in projectDelta.Split(409600))
		{
			PendingOp pendingOp = new PendingOp($"{Environment.ProcessId:x}-{++_opCounter}-{Random.Shared.Next():x}", item, name);
			_pending.Add(pendingOp);
			if (State == LiveState.Live && !_replaying && !_resyncing)
			{
				SendOp(pendingOp);
			}
		}
		LocalEdit?.Invoke(projectDelta);
		Changed?.Invoke();
	}

	private void SendOp(PendingOp op)
	{
		using JsonDocument jsonDocument = JsonDocument.Parse($"{{\"v\":1,\"name\":{JsonSerializer.Serialize(op.Name)},\"delta\":{op.Delta.ToJson()}}}");
		op.Sent = true;
		Send(new SendOp(op.Id, jsonDocument.RootElement.Clone()));
	}

	public void UpdatePresence(PresenceData presence)
	{
		string text = JsonSerializer.Serialize(presence, CollabProtocol.Json);
		long tickCount = Environment.TickCount64;
		if (text == _lastPresence || tickCount - _lastPresenceAt < 100)
		{
			_lastPresence = text;
			return;
		}
		_lastPresence = text;
		_lastPresenceAt = tickCount;
		if (State == LiveState.Live && !_replaying)
		{
			Send(new UpdatePresence(JsonDocument.Parse(text).RootElement.Clone()));
		}
	}

	public void SetSelection(IEnumerable<string> ids)
	{
		if (!CanEdit)
		{
			return;
		}
		HashSet<string> wanted = ids.Where((string id) =>
		{
			int length = id.Length;
			return length > 0 && length <= 256;
		}).Take(256).ToHashSet(StringComparer.Ordinal);
		HashSet<string> mine = (from l in _locks.Values.Where((LockInfo l) =>
			{
				Guid accountId = l.AccountId;
				Guid? guid = You?.AccountId;
				return accountId == guid;
			})
			select l.Id).ToHashSet(StringComparer.Ordinal);
		string[] array = mine.Where((string id) => !wanted.Contains(id)).ToArray();
		string[] array2 = wanted.Where((string id) => !mine.Contains(id)).ToArray();
		_wantedLocks = wanted;
		if (State == LiveState.Live && !_replaying)
		{
			if (array.Length != 0)
			{
				Send(new ReleaseLocks(array));
			}
			if (array2.Length != 0)
			{
				Send(new AcquireLocks("selection", array2));
			}
		}
	}

	public ParticipantInfo? LockedByOther(string id)
	{
		if (_locks.TryGetValue(id, out LockInfo value))
		{
			Guid accountId = value.AccountId;
			Guid? guid = You?.AccountId;
			if (!(accountId == guid))
			{
				return _participants.GetValueOrDefault(value.ParticipantId) ?? new ParticipantInfo(value.ParticipantId, value.AccountId, NameOf(value.AccountId), "editor", DateTimeOffset.UtcNow, null);
			}
		}
		return null;
	}

	public void SendChat(string text)
	{
		text = text.Trim();
		if (text.Length != 0)
		{
			if (text.Length > 2000)
			{
				text = text.Substring(0, 2000);
			}
			Send(new SendChat(text));
		}
	}

	private bool ShouldSnapshot()
	{
		if (CanEdit)
		{
			ParticipantInfo you = You;
			if ((object)you != null)
			{
				if (IsOwner)
				{
					return true;
				}
				if (_participants.Values.Any((ParticipantInfo p) => p.Role == "owner"))
				{
					return false;
				}
				return (from p in _participants.Values
					where SessionRoles.CanEdit(p.Role)
					orderby p.ConnectedAt, p.ParticipantId
					select p).FirstOrDefault()?.ParticipantId == you.ParticipantId;
			}
		}
		return false;
	}

	private void TryUploadSnapshot()
	{
		if (_snapshotWanted && !_uploadingSnapshot && _pending.Count <= 0 && !_replaying && !_resyncing && State == LiveState.Live)
		{
			_snapshotWanted = false;
			UploadSnapshotAsync();
		}
	}

	public void RequestSnapshot()
	{
		if (CanEdit && State != LiveState.Ended)
		{
			_snapshotWanted = true;
			TryUploadSnapshot();
		}
	}

	public async Task<SnapshotInfo?> UploadSnapshotAsync()
	{
		if (_uploadingSnapshot)
		{
			return null;
		}
		_uploadingSnapshot = true;
		Exception ex2 = default;
		try
		{
			long seq = Seq;
			ProjectData project = _document.Project;
			byte[] content = await Task.Run(() => _packager.Pack(project)).ConfigureAwait(continueOnCapturedContext: false);
			return await _client.UploadSnapshotAsync(Code, content, seq, _packager.ContentType, _stop.Token).ConfigureAwait(continueOnCapturedContext: false);
		}
		catch (Exception ex) when (((Func<bool>)delegate
		{
			// Could not convert BlockContainer to single expression
			ex2 = ex;
			return (ex2 is CollabApiException || ex2 is HttpRequestException || ex2 is InvalidDataException || ex2 is IOException) ? true : false;
		}).Invoke())
		{
			_post(() =>
			{
				Notice?.Invoke("The session snapshot could not be saved: " + ex2.Message);
			});
			return null;
		}
		catch (OperationCanceledException)
		{
			return null;
		}
		finally
		{
			_uploadingSnapshot = false;
		}
	}

	public async Task<SnapshotInfo?> SnapshotNowAsync(TimeSpan wait)
	{
		DateTime until = DateTime.UtcNow + wait;
		while ((_pending.Count > 0 || _uploadingSnapshot || _replaying || _resyncing) && State == LiveState.Live && DateTime.UtcNow < until)
		{
			await Task.Delay(100);
		}
		if (_pending.Count > 0 || _resyncing || State != LiveState.Live)
		{
			return null;
		}
		SnapshotInfo snapshot = Session.Snapshot;
		if ((object)snapshot != null && snapshot.Seq == Seq)
		{
			return snapshot;
		}
		return await UploadSnapshotAsync();
	}

	private void End(string reason)
	{
		if (State != LiveState.Ended)
		{
			State = LiveState.Ended;
			EndReason = reason;
			if (_document != null)
			{
				Detach(_document);
			}
			_stop.Cancel();
			_outgoing.Writer.TryComplete();
			Notice?.Invoke(reason);
			Changed?.Invoke();
		}
	}

	public async Task LeaveAsync()
	{
		try
		{
			if (!IsOwner)
			{
				await _client.LeaveSessionAsync(Code).ConfigureAwait(continueOnCapturedContext: false);
			}
		}
		catch (CollabApiException)
		{
		}
		_post(() =>
		{
			End("You left the session.");
		});
	}

	public async Task CloseAsync()
	{
		await _client.CloseSessionAsync(Code).ConfigureAwait(continueOnCapturedContext: false);
		_post(() =>
		{
			End("You closed the session.");
		});
	}

	public async ValueTask DisposeAsync()
	{
		_stop.Cancel();
		_outgoing.Writer.TryComplete();
		if (_receiver != null)
		{
			try
			{
				await _receiver.ConfigureAwait(continueOnCapturedContext: false);
			}
			catch (OperationCanceledException)
			{
			}
		}
		if (State != LiveState.Ended)
		{
			State = LiveState.Ended;
			if (EndReason == null)
			{
				EndReason = "Disconnected from the session.";
			}
			if (_document != null)
			{
				Detach(_document);
			}
		}
	}
}
