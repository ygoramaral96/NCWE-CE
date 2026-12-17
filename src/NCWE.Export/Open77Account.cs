// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Specialized;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Net.Sockets;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace NCWE.Export;

public sealed class Open77Account(Open77Endpoints endpoints, HttpClient? http = null) : IDisposable
{
	private sealed record TokenResponse(string SessionToken, DateTimeOffset ExpiresAtUtc, Guid AccountId, string DisplayName);

	private sealed record MeResponse(Guid AccountId, string Email, bool EmailVerified, string DisplayName, string Role);

	public static readonly TimeSpan SignInTimeout = TimeSpan.FromMinutes(5L);

	private readonly HttpClient _http = http ?? CreateClient();

	private readonly bool _ownsHttp = http == null;

	public Open77Endpoints Endpoints => endpoints;

	private static HttpClient CreateClient()
	{
		return new HttpClient
		{
			Timeout = TimeSpan.FromSeconds(20L),
			DefaultRequestHeaders = 
			{
				UserAgent = 
				{
					new ProductInfoHeaderValue("NCWE-Studio", typeof(Open77Account).Assembly.GetName().Version?.ToString() ?? "1")
				}
			}
		};
	}

	public static (string Verifier, string Challenge, string State) NewPkce()
	{
		string text = Base64Url(RandomNumberGenerator.GetBytes(32));
		return (Verifier: text, Challenge: Challenge(text), State: Base64Url(RandomNumberGenerator.GetBytes(16)));
	}

	public static string Challenge(string verifier)
	{
		return Base64Url(SHA256.HashData(Encoding.ASCII.GetBytes(verifier)));
	}

	public Uri AuthorizeUrl(string redirect, string state, string challenge)
	{
		UriBuilder uriBuilder = new UriBuilder(new Uri(endpoints.Website, "launcher"));
		InlineArray5<string> buffer = default;
		buffer[0] = "redirect_uri=" + Uri.EscapeDataString(redirect);
		buffer[1] = "state=" + state;
		buffer[2] = "code_challenge=" + challenge;
		buffer[3] = "code_challenge_method=S256";
		buffer[4] = "client=ncwe-studio";
		uriBuilder.Query = string.Join('&', (ReadOnlySpan<string?>)buffer);
		return uriBuilder.Uri;
	}

	public async Task<Open77Session> SignInAsync(Action<Uri> openBrowser, TimeSpan timeout, CancellationToken cancellation = default(CancellationToken))
	{
		(string, string, string) tuple = NewPkce();
		string verifier = tuple.Item1;
		string item = tuple.Item2;
		string state = tuple.Item3;
		HttpListener listener = new HttpListener();
		try
		{
			string text = $"http://127.0.0.1:{FreeLoopbackPort()}/callback/";
			listener.Prefixes.Add(text);
			listener.Start();
			openBrowser(AuthorizeUrl(text, state, item));
			using CancellationTokenSource linked = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
			if (timeout > TimeSpan.Zero)
			{
				linked.CancelAfter(timeout);
			}
			using (linked.Token.Register(() =>
			{
				try
				{
					listener.Stop();
					listener.Close();
				}
				catch (ObjectDisposedException)
				{
				}
			}))
			{
				HttpListenerContext httpListenerContext;
				try
				{
					httpListenerContext = await listener.GetContextAsync().ConfigureAwait(continueOnCapturedContext: false);
				}
				catch (Exception ex) when ((ex is HttpListenerException || ex is ObjectDisposedException || ex is InvalidOperationException) ? true : false)
				{
					if (cancellation.IsCancellationRequested)
					{
						throw new OperationCanceledException("Sign-in was cancelled.", cancellation);
					}
					if (linked.IsCancellationRequested)
					{
						throw new TimeoutException("The browser sign-in did not come back in time.");
					}
					throw new OperationCanceledException("Sign-in stopped before the browser came back.");
				}
				NameValueCollection queryString = httpListenerContext.Request.QueryString;
				string code = queryString["code"];
				string text2 = queryString["state"];
				string error = queryString["error"];
				bool ok = error == null && code != null && text2 == state;
				await RespondAsync(httpListenerContext, ok).ConfigureAwait(continueOnCapturedContext: false);
				if (error != null)
				{
					throw new InvalidOperationException((error == "access_denied") ? "Sign-in was declined on open2077.net." : ("Sign-in failed: " + error));
				}
				if (!ok)
				{
					throw new InvalidOperationException("Sign-in returned an invalid or mismatched answer.");
				}
				return await ExchangeAsync(code, verifier, cancellation).ConfigureAwait(continueOnCapturedContext: false);
			}
		}
		finally
		{
			if (listener != null)
			{
				((IDisposable)listener).Dispose();
			}
		}
	}

	public async Task<Open77Session> ExchangeAsync(string code, string verifier, CancellationToken cancellation = default(CancellationToken))
	{
		using HttpResponseMessage response = await _http.PostAsJsonAsync(new Uri(endpoints.Master, "api/v1/accounts/launcher/token"), new
		{
			code = code,
			codeVerifier = verifier
		}, cancellation).ConfigureAwait(continueOnCapturedContext: false);
		if (!response.IsSuccessStatusCode)
		{
			object arg = (int)response.StatusCode;
			throw new InvalidOperationException($"The Open//77 platform refused the sign-in ({arg}{await ErrorCodeAsync(response, cancellation).ConfigureAwait(continueOnCapturedContext: false)}).");
		}
		TokenResponse tokenResponse = (await response.Content.ReadFromJsonAsync<TokenResponse>(cancellation).ConfigureAwait(continueOnCapturedContext: false)) ?? throw new InvalidDataException("The Open//77 platform sent an empty session.");
		Open77Session session = new Open77Session(tokenResponse.AccountId, tokenResponse.DisplayName, tokenResponse.SessionToken, tokenResponse.ExpiresAtUtc);
		try
		{
			return (await RefreshAsync(session, cancellation).ConfigureAwait(continueOnCapturedContext: false)) ?? session;
		}
		catch (HttpRequestException)
		{
			return session;
		}
	}

	public async Task<Open77Session?> RefreshAsync(Open77Session session, CancellationToken cancellation = default(CancellationToken))
	{
		if (session.ExpiresAtUtc <= DateTimeOffset.UtcNow)
		{
			return null;
		}
		using HttpRequestMessage request = new HttpRequestMessage(HttpMethod.Get, new Uri(endpoints.Master, "api/v1/accounts/me"));
		request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", session.Token);
		using HttpResponseMessage response = await _http.SendAsync(request, cancellation).ConfigureAwait(continueOnCapturedContext: false);
		HttpStatusCode statusCode = response.StatusCode;
		if ((statusCode == HttpStatusCode.Unauthorized || statusCode == HttpStatusCode.Forbidden) ? true : false)
		{
			return null;
		}
		if (!response.IsSuccessStatusCode)
		{
			throw new HttpRequestException($"The Open//77 platform answered {(int)response.StatusCode}.");
		}
		MeResponse meResponse = (await response.Content.ReadFromJsonAsync<MeResponse>(cancellation).ConfigureAwait(continueOnCapturedContext: false)) ?? throw new HttpRequestException("The Open//77 platform sent an empty account.");
		return session with
		{
			AccountId = meResponse.AccountId,
			DisplayName = meResponse.DisplayName,
			Email = meResponse.Email,
			EmailVerified = meResponse.EmailVerified,
			Role = meResponse.Role
		};
	}

	public async Task SignOutAsync(Open77Session session, CancellationToken cancellation = default(CancellationToken))
	{
		try
		{
			using HttpRequestMessage request = new HttpRequestMessage(HttpMethod.Post, new Uri(endpoints.Master, "api/v1/accounts/logout"));
			request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", session.Token);
			using (await _http.SendAsync(request, cancellation).ConfigureAwait(continueOnCapturedContext: false))
			{
			}
		}
		catch (Exception ex) when ((ex is HttpRequestException || ex is TaskCanceledException) ? true : false)
		{
		}
	}

	private static async Task<string> ErrorCodeAsync(HttpResponseMessage response, CancellationToken cancellation)
	{
		try
		{
			JsonElement value;
			return (await response.Content.ReadFromJsonAsync<JsonElement>(cancellation).ConfigureAwait(continueOnCapturedContext: false)).TryGetProperty("code", out value) ? (", " + value.GetString()) : "";
		}
		catch (Exception ex) when ((ex is JsonException || ex is NotSupportedException || ex is HttpRequestException) ? true : false)
		{
			return "";
		}
	}

	private static async Task RespondAsync(HttpListenerContext context, bool ok)
	{
		byte[] bytes = Encoding.UTF8.GetBytes(CallbackPage(ok));
		context.Response.ContentType = "text/html; charset=utf-8";
		context.Response.StatusCode = (ok ? 200 : 400);
		context.Response.ContentLength64 = bytes.Length;
		await context.Response.OutputStream.WriteAsync(bytes).ConfigureAwait(continueOnCapturedContext: false);
		context.Response.Close();
	}

	private static string CallbackPage(bool ok)
	{
		string value = (ok ? "Signed in" : "Sign-in failed");
		string value2 = (ok ? "You're signed in to NCWE Studio" : "Something went wrong");
		string value3 = (ok ? "You can close this tab and return to NCWE Studio." : "Return to NCWE Studio and try again.");
		string value4 = (ok ? "#22d8e2" : "#ff5964");
		return $"<!doctype html>\n<html lang=\"en\"><head><meta charset=\"utf-8\"><meta name=\"viewport\" content=\"width=device-width,initial-scale=1\"><title>NCWE Studio · OPEN//77</title>\n<style>\n  :root {{ color-scheme: dark; }} html,body {{ height:100%; margin:0; }}\n  body {{ font-family:'Segoe UI',system-ui,sans-serif; background:#050b14; color:#e5e9ec; display:flex; align-items:center; justify-content:center; text-align:center; }}\n  .card {{ max-width:440px; padding:40px 44px; margin:20px; background:#0a1626; border:1px solid #1c334a; border-radius:14px; box-shadow:0 24px 60px rgba(0,0,0,.5); }}\n  .brand {{ font-weight:800; letter-spacing:.28em; font-size:14px; color:#8fa3b8; }} .brand b {{ color:#e5e9ec; }}\n  .kicker {{ margin-top:26px; font-size:12px; letter-spacing:.22em; text-transform:uppercase; color:{value4}; }}\n  h1 {{ margin:.35em 0 .2em; font-size:24px; }} p {{ margin:.4em 0 0; color:#9fb0c2; line-height:1.5; }}\n  .dot {{ display:inline-block; width:9px; height:9px; border-radius:50%; background:{value4}; margin-right:8px; vertical-align:middle; }}\n</style></head>\n<body><div class=\"card\"><div class=\"brand\">NCWE STUDIO · OPEN<b>//</b>77</div><div class=\"kicker\"><span class=\"dot\"></span>{value}</div><h1>{value2}</h1><p>{value3}</p></div>\n<script>setTimeout(function () {{ try {{ window.close(); }} catch (e) {{}} }}, 800);</script></body></html>";
	}

	private static int FreeLoopbackPort()
	{
		using TcpListener tcpListener = new TcpListener(IPAddress.Loopback, 0);
		tcpListener.Start();
		int port = ((IPEndPoint)tcpListener.LocalEndpoint).Port;
		tcpListener.Stop();
		return port;
	}

	private static string Base64Url(byte[] bytes)
	{
		return Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-')
			.Replace('/', '_');
	}

	public void Dispose()
	{
		if (_ownsHttp)
		{
			_http.Dispose();
		}
	}
}
