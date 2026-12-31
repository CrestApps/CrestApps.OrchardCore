using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Text;

namespace CrestApps.OrchardCore.Tests.Modules.AI.DataSources;

/// <summary>
/// A PostgreSQL server on this machine that signs everybody in, answers every query with one article, and counts the
/// connections it was opened. Connect with <see cref="ConnectionString"/>, which asks for no types and no reset.
/// </summary>
internal sealed class FakePostgreSqlServer : IDisposable
{
    private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
    private readonly CancellationTokenSource _stop = new();
    private readonly ConcurrentBag<TcpClient> _clients = [];
    private int _connections;
    private int _queries;

    public FakePostgreSqlServer()
    {
        _listener.Start();
        _ = Task.Run(AcceptAsync, CancellationToken.None);
    }

    /// <summary>
    /// Gets how many connections signed in.
    /// </summary>
    public int Connections => Volatile.Read(ref _connections);

    /// <summary>
    /// Gets how many queries were sent.
    /// </summary>
    public int Queries => Volatile.Read(ref _queries);

    /// <summary>
    /// Gets or sets a value indicating whether queries get no answer.
    /// </summary>
    public bool IsSilent { get; set; }

    /// <summary>
    /// Gets or sets how many answers have columns of a type the client doesn't know, as after a type was added to the
    /// database.
    /// </summary>
    public int AnswersOfAnUnknownType { get; set; }

    /// <summary>
    /// Gets the server's port.
    /// </summary>
    public int Port => ((IPEndPoint)_listener.LocalEndpoint).Port;

    /// <summary>
    /// Gets a connection string for the server.
    /// </summary>
    /// <param name="database">The database to name.</param>
    public string ConnectionString(string database = "articles")
        => $"Host=127.0.0.1;Port={Port};Database={database};Username=reader;Password=secret;SSL Mode=Disable;GSS Encryption Mode=Disable;Server Compatibility Mode=NoTypeLoading;No Reset On Close=true;Timeout=5;Command Timeout=5";

    /// <summary>
    /// Closes every connection, as a restart does. New ones are welcome.
    /// </summary>
    public void CloseConnections()
    {
        while (_clients.TryTake(out var client))
        {
            client.Close();
        }
    }

    public void Dispose()
    {
        _stop.Cancel();
        _listener.Stop();
        _stop.Dispose();
    }

    private async Task AcceptAsync()
    {
        while (!_stop.IsCancellationRequested)
        {
            TcpClient client;

            try
            {
                client = await _listener.AcceptTcpClientAsync(_stop.Token);
            }
            catch (Exception exception) when (exception is OperationCanceledException or ObjectDisposedException or SocketException)
            {
                return;
            }

            _clients.Add(client);
            _ = Task.Run(() => ServeAsync(client), CancellationToken.None);
        }
    }

    private async Task ServeAsync(TcpClient client)
    {
        using (client)
        {
            try
            {
                var stream = client.GetStream();

                await ReadBodyAsync(stream);
                Interlocked.Increment(ref _connections);
                await stream.WriteAsync(new Messages()
                    .Add('R', [0, 0, 0, 0])
                    .Add('S', Text("server_version", "16.0"))
                    .Add('S', Text("client_encoding", "UTF8"))
                    .Add('K', [0, 0, 0, 1, 0, 0, 0, 1])
                    .Ready(), _stop.Token);

                var kind = new byte[1];

                while (await stream.ReadAsync(kind, _stop.Token) == 1)
                {
                    await ReadBodyAsync(stream);

                    // The client sends a query as several messages and waits for the answer after its Sync.
                    if (kind[0] == (byte)'S')
                    {
                        Interlocked.Increment(ref _queries);

                        if (IsSilent)
                        {
                            continue;
                        }

                        await stream.WriteAsync(OneArticle(isTypeKnown: AnswersOfAnUnknownType-- <= 0), _stop.Token);
                    }
                    else if (kind[0] == (byte)'X')
                    {
                        return;
                    }
                }
            }
            catch (Exception exception) when (exception is OperationCanceledException or IOException or ObjectDisposedException)
            {
            }
        }
    }

    private async Task<byte[]> ReadBodyAsync(NetworkStream stream)
    {
        var length = new byte[4];
        await stream.ReadExactlyAsync(length, _stop.Token);
        var body = new byte[BinaryPrimitives.ReadInt32BigEndian(length) - 4];
        await stream.ReadExactlyAsync(body, _stop.Token);

        return body;
    }

    private static byte[] OneArticle(bool isTypeKnown)
    {
        // The type text, or a number no type has.
        byte[] type = isTypeKnown ? [0, 0, 0, 25] : [0, 1, 0x86, 0x9f];
        string[] columns = ["id", "title"];
        string[] values = ["1", "First article"];
        var description = new List<byte> { 0, (byte)columns.Length };
        var row = new List<byte> { 0, (byte)values.Length };

        foreach (var column in columns)
        {
            description.AddRange(Text(column));

            // No table or column, the type, any length, no modifier, sent as binary.
            description.AddRange([0, 0, 0, 0, 0, 0, .. type, 0xff, 0xff, 0xff, 0xff, 0xff, 0xff, 0, 1]);
        }

        foreach (var value in values)
        {
            var bytes = Encoding.UTF8.GetBytes(value);
            row.AddRange([0, 0, 0, (byte)bytes.Length, .. bytes]);
        }

        return new Messages()
            .Add('1', [])
            .Add('2', [])
            .Add('T', [.. description])
            .Add('D', [.. row])
            .Add('C', Text("SELECT 1"))
            .Ready();
    }

    private static byte[] Text(params string[] values)
        => [.. values.SelectMany(value => Encoding.UTF8.GetBytes(value).Append((byte)0))];

    private sealed class Messages
    {
        private readonly List<byte> _bytes = [];

        public Messages Add(char kind, byte[] body)
        {
            var length = new byte[4];
            BinaryPrimitives.WriteInt32BigEndian(length, body.Length + 4);
            _bytes.AddRange([(byte)kind, .. length, .. body]);

            return this;
        }

        public byte[] Ready()
            => [.. Add('Z', [(byte)'I'])._bytes];
    }
}
