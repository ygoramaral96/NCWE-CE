using System;
using System.Collections.Generic;
using System.Net.WebSockets;
using System.Threading;
using System.Threading.Tasks;

namespace NCWE.Collab;

public delegate Task<WebSocket> LiveConnector(Uri uri, IReadOnlyDictionary<string, string> headers, string subprotocol, CancellationToken cancellation);
