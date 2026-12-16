using System;
using System.IO;
using System.Net.WebSockets;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace NCWE.Collab;

public sealed class CollabLiveConnection(WebSocket socket) : IAsyncDisposable
{
	private readonly SemaphoreSlim _send = new SemaphoreSlim(1, 1);

	private readonly byte[] _buffer = new byte[65536];

	public WebSocketState State => socket.State;

	public WebSocketCloseStatus? CloseStatus => socket.CloseStatus;

	public string? CloseDescription => socket.CloseStatusDescription;

	public async Task SendAsync(ClientMessage message, CancellationToken cancellation = default(CancellationToken))
	{
		byte[] frame = JsonSerializer.SerializeToUtf8Bytes(message, CollabProtocol.Json);
		await _send.WaitAsync(cancellation).ConfigureAwait(continueOnCapturedContext: false);
		try
		{
			await socket.SendAsync(frame, WebSocketMessageType.Text, endOfMessage: true, cancellation).ConfigureAwait(continueOnCapturedContext: false);
		}
		finally
		{
			_send.Release();
		}
	}

	public async Task<ServerMessage?> ReceiveAsync(CancellationToken cancellation = default(CancellationToken))
	{
		using MemoryStream message = new MemoryStream();
		WebSocketReceiveResult webSocketReceiveResult;
		do
		{
			try
			{
				webSocketReceiveResult = await socket.ReceiveAsync(_buffer, cancellation).ConfigureAwait(continueOnCapturedContext: false);
			}
			catch (Exception ex) when ((ex is WebSocketException || ex is IOException || ex is ObjectDisposedException) ? true : false)
			{
				return null;
			}
			if (webSocketReceiveResult.MessageType == WebSocketMessageType.Close)
			{
				if (socket.State == WebSocketState.CloseReceived)
				{
					try
					{
						await socket.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, "", CancellationToken.None).ConfigureAwait(continueOnCapturedContext: false);
					}
					catch (Exception ex2) when ((ex2 is WebSocketException || ex2 is IOException || ex2 is ObjectDisposedException) ? true : false)
					{
					}
				}
				return null;
			}
			message.Write(_buffer, 0, webSocketReceiveResult.Count);
		}
		while (!webSocketReceiveResult.EndOfMessage);
		return JsonSerializer.Deserialize<ServerMessage>(message.ToArray(), CollabProtocol.Json);
	}

	public async Task CloseAsync(CancellationToken cancellation = default(CancellationToken))
	{
		if (socket.State == WebSocketState.Open)
		{
			try
			{
				await socket.CloseAsync(WebSocketCloseStatus.NormalClosure, "Bye.", cancellation).ConfigureAwait(continueOnCapturedContext: false);
			}
			catch (Exception ex) when ((ex is WebSocketException || ex is IOException || ex is ObjectDisposedException) ? true : false)
			{
			}
		}
	}

	public async ValueTask DisposeAsync()
	{
		using CancellationTokenSource timeout = new CancellationTokenSource(TimeSpan.FromSeconds(3L));
		try
		{
			await CloseAsync(timeout.Token).ConfigureAwait(continueOnCapturedContext: false);
		}
		catch (OperationCanceledException)
		{
		}
		socket.Dispose();
		_send.Dispose();
	}
}
