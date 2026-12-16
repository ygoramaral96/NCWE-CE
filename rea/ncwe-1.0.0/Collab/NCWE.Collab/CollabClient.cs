using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Net.WebSockets;
using System.Security.Cryptography;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace NCWE.Collab;

public sealed class CollabClient : IDisposable
{
	private readonly HttpClient _http;

	private readonly HttpClient? _storage;

	private readonly bool _ownsHttp;

	private readonly LiveConnector _connect;

	public Uri Service { get; }

	public string Token { get; set; }

	public CollabClient(Uri service, string token, HttpClient? http = null, LiveConnector? connect = null, HttpClient? storage = null)
	{
		_storage = storage;
		Service = (service.AbsoluteUri.EndsWith('/') ? service : new Uri(service.AbsoluteUri + "/"));
		Token = token;
		_http = http ?? new HttpClient
		{
			Timeout = TimeSpan.FromMinutes(10L)
		};
		_ownsHttp = http == null;
		_connect = connect ?? new LiveConnector(ConnectDefault);
	}

	public Task<MeResponse> MeAsync(CancellationToken cancellation = default(CancellationToken))
	{
		return Send<MeResponse>(HttpMethod.Get, "v1/me", null, cancellation);
	}

	public async Task<SessionInfo> CreateSessionAsync(CreateSessionRequest request, CancellationToken cancellation = default(CancellationToken))
	{
		return (await Send<CreateSessionResponse>(HttpMethod.Post, "v1/sessions", request, cancellation)).Session;
	}

	public async Task<IReadOnlyList<SessionInfo>> ListSessionsAsync(CancellationToken cancellation = default(CancellationToken))
	{
		return (await Send<SessionListResponse>(HttpMethod.Get, "v1/sessions", null, cancellation)).Sessions;
	}

	public Task<SessionInfo> GetSessionAsync(string code, CancellationToken cancellation = default(CancellationToken))
	{
		return Send<SessionInfo>(HttpMethod.Get, "v1/sessions/" + Code(code), null, cancellation);
	}

	public Task<SessionPreview> PreviewSessionAsync(string code, CancellationToken cancellation = default(CancellationToken))
	{
		return Send<SessionPreview>(HttpMethod.Get, "v1/sessions/" + Code(code) + "/preview", null, cancellation);
	}

	public async Task<SessionInfo> JoinSessionAsync(string code, string password, CancellationToken cancellation = default(CancellationToken))
	{
		return (await Send<JoinSessionResponse>(HttpMethod.Post, "v1/sessions/" + Code(code) + "/join", new JoinSessionRequest(password), cancellation)).Session;
	}

	public Task LeaveSessionAsync(string code, CancellationToken cancellation = default(CancellationToken))
	{
		return Send(HttpMethod.Post, "v1/sessions/" + Code(code) + "/leave", null, cancellation);
	}

	public Task<SessionInfo> UpdateSessionAsync(string code, UpdateSessionRequest request, CancellationToken cancellation = default(CancellationToken))
	{
		return Send<SessionInfo>(HttpMethod.Patch, "v1/sessions/" + Code(code), request, cancellation);
	}

	public Task CloseSessionAsync(string code, CancellationToken cancellation = default(CancellationToken))
	{
		return Send(HttpMethod.Delete, "v1/sessions/" + Code(code), null, cancellation);
	}

	public async Task<IReadOnlyList<MemberInfo>> MembersAsync(string code, CancellationToken cancellation = default(CancellationToken))
	{
		return (await Send<MemberListResponse>(HttpMethod.Get, "v1/sessions/" + Code(code) + "/members", null, cancellation)).Members;
	}

	public Task KickAsync(string code, Guid account, bool ban = false, string? reason = null, CancellationToken cancellation = default(CancellationToken))
	{
		return Send(HttpMethod.Post, "v1/sessions/" + Code(code) + "/kick", new KickRequest(account, ban, reason), cancellation);
	}

	public async Task<IReadOnlyList<BanInfo>> BansAsync(string code, CancellationToken cancellation = default(CancellationToken))
	{
		return (await Send<BanListResponse>(HttpMethod.Get, "v1/sessions/" + Code(code) + "/bans", null, cancellation)).Bans;
	}

	public Task UnbanAsync(string code, Guid account, CancellationToken cancellation = default(CancellationToken))
	{
		return Send(HttpMethod.Delete, $"v1/sessions/{Code(code)}/bans/{account}", null, cancellation);
	}

	public Task SetRoleAsync(string code, Guid account, string role, CancellationToken cancellation = default(CancellationToken))
	{
		return Send(HttpMethod.Post, "v1/sessions/" + Code(code) + "/role", new RoleRequest(account, role), cancellation);
	}

	public Task<SessionInfo> TransferAsync(string code, Guid account, CancellationToken cancellation = default(CancellationToken))
	{
		return Send<SessionInfo>(HttpMethod.Post, "v1/sessions/" + Code(code) + "/transfer", new TransferRequest(account), cancellation);
	}

	public async Task<SnapshotInfo> UploadSnapshotAsync(string code, byte[] content, long seq, string? contentType = null, CancellationToken cancellation = default(CancellationToken))
	{
		BeginSnapshotResponse begin = await Send<BeginSnapshotResponse>(HttpMethod.Post, "v1/sessions/" + Code(code) + "/snapshots", new BeginSnapshotRequest(content.LongLength, Sha256(content), seq, contentType), cancellation);
		await UploadAsync(begin.Upload, content, cancellation);
		return (await Send<SnapshotResponse>(HttpMethod.Post, $"v1/sessions/{Code(code)}/snapshots/{begin.SnapshotId}/commit", null, cancellation)).Snapshot;
	}

	public async Task<(SnapshotInfo Snapshot, byte[] Content)> DownloadSnapshotAsync(string code, CancellationToken cancellation = default(CancellationToken))
	{
		SnapshotDownloadResponse snapshotDownloadResponse = await Send<SnapshotDownloadResponse>(HttpMethod.Get, "v1/sessions/" + Code(code) + "/snapshot", null, cancellation);
		SnapshotInfo snapshot = snapshotDownloadResponse.Snapshot;
		return (Snapshot: snapshot, Content: await DownloadAsync(snapshotDownloadResponse.Download, cancellation));
	}

	public Task<VersionDownloadResponse> SaveSnapshotToCloudAsync(string code, SaveSnapshotRequest request, CancellationToken cancellation = default(CancellationToken))
	{
		return Send<VersionDownloadResponse>(HttpMethod.Post, "v1/sessions/" + Code(code) + "/snapshot/save", request, cancellation);
	}

	public Task<ProjectListResponse> ListProjectsAsync(CancellationToken cancellation = default(CancellationToken))
	{
		return Send<ProjectListResponse>(HttpMethod.Get, "v1/projects", null, cancellation);
	}

	public async Task<CloudProjectInfo> CreateProjectAsync(string name, string? description = null, CancellationToken cancellation = default(CancellationToken))
	{
		return (await Send<ProjectResponse>(HttpMethod.Post, "v1/projects", new CreateProjectRequest(name, description), cancellation)).Project;
	}

	public Task<ProjectDetailsResponse> GetProjectAsync(Guid project, CancellationToken cancellation = default(CancellationToken))
	{
		return Send<ProjectDetailsResponse>(HttpMethod.Get, $"v1/projects/{project}", null, cancellation);
	}

	public async Task<CloudProjectInfo> UpdateProjectAsync(Guid project, UpdateProjectRequest request, CancellationToken cancellation = default(CancellationToken))
	{
		return (await Send<ProjectResponse>(HttpMethod.Patch, $"v1/projects/{project}", request, cancellation)).Project;
	}

	public Task DeleteProjectAsync(Guid project, CancellationToken cancellation = default(CancellationToken))
	{
		return Send(HttpMethod.Delete, $"v1/projects/{project}", null, cancellation);
	}

	public async Task<CloudVersionInfo> UploadVersionAsync(Guid project, byte[] content, string? note = null, string? contentType = null, CancellationToken cancellation = default(CancellationToken), int? baseVersion = null)
	{
		BeginVersionResponse begin = await Send<BeginVersionResponse>(HttpMethod.Post, $"v1/projects/{project}/versions", new BeginVersionRequest(content.LongLength, Sha256(content), note, contentType, baseVersion), cancellation);
		await UploadAsync(begin.Upload, content, cancellation);
		return (await Send<VersionResponse>(HttpMethod.Post, $"v1/projects/{project}/versions/{begin.Version.Version}/commit", null, cancellation)).Version;
	}

	public async Task<(CloudVersionInfo Version, byte[] Content)> DownloadVersionAsync(Guid project, int? version = null, CancellationToken cancellation = default(CancellationToken))
	{
		VersionDownloadResponse versionDownloadResponse = await Send<VersionDownloadResponse>(HttpMethod.Get, $"v1/projects/{project}/versions/{((!version.HasValue) ? "latest" : version.GetValueOrDefault().ToString(CultureInfo.InvariantCulture))}/download", null, cancellation);
		CloudVersionInfo version2 = versionDownloadResponse.Version;
		return (Version: version2, Content: await DownloadAsync(versionDownloadResponse.Download, cancellation));
	}

	public Task DeleteVersionAsync(Guid project, int version, CancellationToken cancellation = default(CancellationToken))
	{
		return Send(HttpMethod.Delete, $"v1/projects/{project}/versions/{version}", null, cancellation);
	}

	public async Task<ProjectInviteInfo> CreateInviteAsync(Guid project, string? role = null, int? expiresInHours = null, CancellationToken cancellation = default(CancellationToken))
	{
		return (await Send<InviteResponse>(HttpMethod.Post, $"v1/projects/{project}/invite", new CreateInviteRequest(role, expiresInHours), cancellation)).Invite;
	}

	public Task RevokeInviteAsync(Guid project, CancellationToken cancellation = default(CancellationToken))
	{
		return Send(HttpMethod.Delete, $"v1/projects/{project}/invite", null, cancellation);
	}

	public async Task<CloudProjectInfo> JoinSharedAsync(string code, CancellationToken cancellation = default(CancellationToken))
	{
		return (await Send<ProjectResponse>(HttpMethod.Post, "v1/shared/join", new JoinSharedRequest(code), cancellation)).Project;
	}

	public async Task<IReadOnlyList<ProjectMemberInfo>> ProjectMembersAsync(Guid project, CancellationToken cancellation = default(CancellationToken))
	{
		return (await Send<ProjectMembersResponse>(HttpMethod.Get, $"v1/projects/{project}/members", null, cancellation)).Members;
	}

	public Task SetProjectRoleAsync(Guid project, Guid account, string role, CancellationToken cancellation = default(CancellationToken))
	{
		return Send(HttpMethod.Patch, $"v1/projects/{project}/members/{account}", new ProjectRoleRequest(role), cancellation);
	}

	public Task RemoveProjectMemberAsync(Guid project, Guid account, CancellationToken cancellation = default(CancellationToken))
	{
		return Send(HttpMethod.Delete, $"v1/projects/{project}/members/{account}", null, cancellation);
	}

	public Task<ProjectLiveResponse> OpenProjectLiveAsync(Guid project, CancellationToken cancellation = default(CancellationToken))
	{
		return Send<ProjectLiveResponse>(HttpMethod.Post, $"v1/projects/{project}/live", null, cancellation);
	}

	public Task<MeResponse> SetAccountLimitsAsync(Guid account, SetAccountLimitsRequest request, CancellationToken cancellation = default(CancellationToken))
	{
		return Send<MeResponse>(HttpMethod.Put, $"v1/dev/accounts/{account}/limits", request, cancellation);
	}

	public async Task<CollabLiveConnection> ConnectAsync(string code, long? since = null, string? clientName = null, CancellationToken cancellation = default(CancellationToken))
	{
		string[] array = new string[2];
		object obj;
		if (since.HasValue)
		{
			long valueOrDefault = since.GetValueOrDefault();
			obj = $"since={valueOrDefault}";
		}
		else
		{
			obj = null;
		}
		array[0] = (string)obj;
		object obj2;
		if (clientName != null)
		{
			obj2 = "client=" + Uri.EscapeDataString(clientName);
		}
		else
		{
			obj2 = null;
		}
		array[1] = (string)obj2;
		string text = string.Join('&', array.OfType<string>());
		Uri uri = new Uri(Service, "v1/sessions/" + Code(code) + "/live" + ((text.Length > 0) ? ("?" + text) : ""));
		Uri uri2 = new UriBuilder(uri)
		{
			Scheme = ((uri.Scheme == Uri.UriSchemeHttps) ? "wss" : "ws")
		}.Uri;
		return new CollabLiveConnection(await _connect(uri2, new Dictionary<string, string> { ["Authorization"] = "Bearer " + Token }, "ncwe-collab.v1", cancellation).ConfigureAwait(continueOnCapturedContext: false));
	}

	private static async Task<WebSocket> ConnectDefault(Uri uri, IReadOnlyDictionary<string, string> headers, string subprotocol, CancellationToken cancellation)
	{
		ClientWebSocket socket = new ClientWebSocket();
		socket.Options.AddSubProtocol(subprotocol);
		socket.Options.KeepAliveInterval = TimeSpan.FromSeconds(15L);
		socket.Options.CollectHttpResponseDetails = true;
		foreach (var (headerName, headerValue) in headers)
		{
			socket.Options.SetRequestHeader(headerName, headerValue);
		}
		await socket.ConnectAsync(uri, cancellation).ConfigureAwait(continueOnCapturedContext: false);
		return socket;
	}

	public static string Sha256(byte[] content)
	{
		return Convert.ToHexStringLower(SHA256.HashData(content));
	}

	private static string Code(string code)
	{
		return Uri.EscapeDataString(code);
	}

	private async Task UploadAsync(UploadInstructions upload, byte[] content, CancellationToken cancellation)
	{
		Uri uri = new Uri(Service, upload.Url);
		using HttpRequestMessage request = new HttpRequestMessage(new HttpMethod(upload.Method), uri)
		{
			Content = new ByteArrayContent(content)
		};
		foreach (var (name, value) in upload.Headers)
		{
			if (!request.Headers.TryAddWithoutValidation(name, value))
			{
				request.Content.Headers.TryAddWithoutValidation(name, value);
			}
		}
		using HttpResponseMessage httpResponseMessage = await ClientFor(uri).SendAsync(request, cancellation).ConfigureAwait(continueOnCapturedContext: false);
		if (!httpResponseMessage.IsSuccessStatusCode)
		{
			throw new CollabApiException((int)httpResponseMessage.StatusCode, "upload_failed", $"Object storage refused the upload ({(int)httpResponseMessage.StatusCode}).");
		}
	}

	private async Task<byte[]> DownloadAsync(DownloadInstructions download, CancellationToken cancellation)
	{
		Uri uri = new Uri(Service, download.Url);
		using HttpResponseMessage response = await ClientFor(uri).GetAsync(uri, cancellation).ConfigureAwait(continueOnCapturedContext: false);
		if (!response.IsSuccessStatusCode)
		{
			throw new CollabApiException((int)response.StatusCode, "download_failed", $"Object storage refused the download ({(int)response.StatusCode}).");
		}
		byte[] array = await response.Content.ReadAsByteArrayAsync(cancellation).ConfigureAwait(continueOnCapturedContext: false);
		if (!string.Equals(Sha256(array), download.Sha256, StringComparison.OrdinalIgnoreCase))
		{
			throw new CollabApiException(500, "corrupt_download", "The downloaded file does not match its SHA-256.");
		}
		return array;
	}

	private HttpClient ClientFor(Uri target)
	{
		if (_storage == null || string.Equals(target.Authority, Service.Authority, StringComparison.OrdinalIgnoreCase))
		{
			return _http;
		}
		return _storage;
	}

	private async Task<HttpResponseMessage> Raw(HttpMethod method, string path, object? body, CancellationToken cancellation)
	{
		using HttpRequestMessage request = new HttpRequestMessage(method, new Uri(Service, path));
		request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", Token);
		if (body != null)
		{
			request.Content = JsonContent.Create(body, body.GetType(), null, CollabProtocol.Json);
		}
		HttpResponseMessage response = await _http.SendAsync(request, cancellation).ConfigureAwait(continueOnCapturedContext: false);
		if (response.IsSuccessStatusCode)
		{
			return response;
		}
		using (response)
		{
			ApiError error = null;
			try
			{
				error = (await response.Content.ReadFromJsonAsync<ApiErrorResponse>(CollabProtocol.Json, cancellation).ConfigureAwait(continueOnCapturedContext: false))?.Error;
			}
			catch (Exception ex) when ((ex is JsonException || ex is NotSupportedException) ? true : false)
			{
			}
			throw new CollabApiException((int)response.StatusCode, error?.Code ?? ("http_" + (int)response.StatusCode), error?.Message ?? response.ReasonPhrase ?? "Request failed.");
		}
	}

	private async Task<T> Send<T>(HttpMethod method, string path, object? body, CancellationToken cancellation)
	{
		using HttpResponseMessage response = await Raw(method, path, body, cancellation).ConfigureAwait(continueOnCapturedContext: false);
		T val = await response.Content.ReadFromJsonAsync<T>(CollabProtocol.Json, cancellation).ConfigureAwait(continueOnCapturedContext: false);
		if (val == null)
		{
			throw new CollabApiException((int)response.StatusCode, "empty_response", "The service sent an empty answer.");
		}
		return val;
	}

	private async Task Send(HttpMethod method, string path, object? body, CancellationToken cancellation)
	{
		using (await Raw(method, path, body, cancellation).ConfigureAwait(continueOnCapturedContext: false))
		{
		}
	}

	public void Dispose()
	{
		if (_ownsHttp)
		{
			_http.Dispose();
		}
	}
}
