using System.Net;
using System.Net.Sockets;
using System.Net.WebSockets;
using System.Text;

namespace CrestApps.OrchardCore.Tests.Modules.AI.Api;

/// <summary>
/// A custom LLM server on this machine, which answers each turn and keeps the credentials it was called with.
/// </summary>
internal sealed class CustomLlmServer : IDisposable
{
    private readonly HttpListener _listener = new();

    public CustomLlmServer()
    {
        using (var probe = new TcpListener(IPAddress.Loopback, 0))
        {
            probe.Start();
            Address = $"ws://127.0.0.1:{((IPEndPoint)probe.LocalEndpoint).Port}/agent";
        }

        _listener.Prefixes.Add(Address.Replace("ws://", "http://", StringComparison.Ordinal) + "/");
        _listener.Start();
        _ = AnswerAsync();
    }

    public string Address { get; }

    /// <summary>
    /// Gets the Authorization header of each call, empty for a call without one.
    /// </summary>
    public List<string> Authorizations { get; } = [];

    public void Dispose()
        => _listener.Close();

    private async Task AnswerAsync()
    {
        while (_listener.IsListening)
        {
            HttpListenerContext context;

            try
            {
                context = await _listener.GetContextAsync();
            }
            catch (Exception exception) when (exception is HttpListenerException or ObjectDisposedException)
            {
                return;
            }

            Authorizations.Add(context.Request.Headers["Authorization"] ?? string.Empty);

            var socket = (await context.AcceptWebSocketAsync(subProtocol: null)).WebSocket;
            await socket.ReceiveAsync(new byte[8192], CancellationToken.None);
            await socket.SendAsync(Encoding.UTF8.GetBytes("""{"type":"delta","content":"Hello."}"""), WebSocketMessageType.Text, true, CancellationToken.None);
            await socket.SendAsync(Encoding.UTF8.GetBytes("""{"type":"done"}"""), WebSocketMessageType.Text, true, CancellationToken.None);
        }
    }
}
