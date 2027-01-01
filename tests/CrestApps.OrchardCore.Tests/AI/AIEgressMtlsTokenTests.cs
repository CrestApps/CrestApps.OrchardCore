using System.Collections.Concurrent;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using CrestApps.Core.AI.Services;
using CrestApps.OrchardCore.AI.Core;
using CrestApps.OrchardCore.Core.Http;
using CrestApps.OrchardCore.Tests.Modules.ContactCenter.Integration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace CrestApps.OrchardCore.Tests.AI;

/// <summary>
/// C13 (review 11): CrestApps.Core's <c>DefaultOAuth2TokenService.AcquireTokenWithMtlsAsync</c> sends the token request
/// through a bare <see cref="HttpClientHandler"/>, so a connection's mTLS token endpoint reached any address and followed
/// redirects. These tests resolve the token service as the AI features register it (the package's registration, then
/// <see cref="AIEgress.AddAIEgressGuards"/>) and send to a token server on this machine.
/// </summary>
public sealed class AIEgressMtlsTokenTests
{
    [Fact]
    public async Task AnMtlsTokenRequest_ToTheSiteOwnNetwork_IsRefused()
    {
        using var server = new TokenServer();
        using var services = CreateServices(allowPrivateNetwork: false);
        using var scope = services.CreateScope();
        var tokens = scope.ServiceProvider.GetRequiredService<IOAuth2TokenService>();

        var exception = await Assert.ThrowsAsync<HttpRequestException>(() => tokens.AcquireTokenWithMtlsAsync(
            $"http://127.0.0.1:{server.Port}/token",
            "client",
            CreateCertificate(),
            cancellationToken: TestContext.Current.CancellationToken));

        Assert.Contains(EgressNetwork.RefusedMessage, exception.Message, StringComparison.Ordinal);
        Assert.Empty(server.Requests);
    }

    [Fact]
    public async Task AnMtlsTokenRequest_WhereTheHostAllowsAPrivateNetwork_GetsTheToken()
    {
        using var server = new TokenServer();
        using var services = CreateServices(allowPrivateNetwork: true);
        using var scope = services.CreateScope();
        var tokens = scope.ServiceProvider.GetRequiredService<IOAuth2TokenService>();

        var token = await tokens.AcquireTokenWithMtlsAsync(
            $"http://127.0.0.1:{server.Port}/token",
            "client",
            CreateCertificate(),
            scopes: "read",
            cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal("issued-token", token);
        var request = Assert.Single(server.Requests);
        Assert.Contains("grant_type=client_credentials", request, StringComparison.Ordinal);
        Assert.Contains("client_id=client", request, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AnMtlsTokenRequest_RedirectedToAnotherOrigin_IsNotFollowed()
    {
        using var other = new TokenServer();
        using var origin = new TokenServer(_ => $"HTTP/1.1 307 Temporary Redirect\r\nLocation: http://127.0.0.1:{other.Port}/token\r\nContent-Length: 0\r\nConnection: close\r\n\r\n");
        using var services = CreateServices(allowPrivateNetwork: true);
        using var scope = services.CreateScope();
        var tokens = scope.ServiceProvider.GetRequiredService<IOAuth2TokenService>();

        await Assert.ThrowsAsync<HttpRequestException>(() => tokens.AcquireTokenWithMtlsAsync(
            $"http://127.0.0.1:{origin.Port}/token",
            "client",
            CreateCertificate(),
            cancellationToken: TestContext.Current.CancellationToken));

        Assert.Empty(other.Requests);
    }

    [Fact]
    public async Task AnMtlsToken_IsCachedForItsCertificate_NotForAnotherConnectionNamingTheSameClient()
    {
        // Arrange
        // Review 3: the cache key was the endpoint, client and scopes only, and the memory cache is shared by every
        // tenant, so a connection naming the same client with any certificate got another connection's token.
        using var server = new TokenServer();
        using var services = CreateServices(allowPrivateNetwork: true);
        var endpoint = $"http://127.0.0.1:{server.Port}/token";

        // Act
        string first;
        string second;
        string again;

        using (var scope = services.CreateScope())
        {
            var tokens = scope.ServiceProvider.GetRequiredService<IOAuth2TokenService>();
            var certificate = CreateCertificate();
            first = await tokens.AcquireTokenWithMtlsAsync(endpoint, "client", certificate, scopes: "read", cancellationToken: TestContext.Current.CancellationToken);
            again = await tokens.AcquireTokenWithMtlsAsync(endpoint, "client", certificate, scopes: "read", cancellationToken: TestContext.Current.CancellationToken);
            second = await tokens.AcquireTokenWithMtlsAsync(endpoint, "client", CreateCertificate(), scopes: "read", cancellationToken: TestContext.Current.CancellationToken);
        }

        // Assert
        Assert.Equal("issued-token", first);
        Assert.Equal("issued-token", again);
        Assert.Equal("issued-token", second);

        // The same certificate is answered from the cache; another one asks the endpoint itself.
        Assert.Equal(2, server.Requests.Length);
    }

    [Fact]
    public async Task AClientSecretToken_IsCachedForItsSecret_NotForAnotherConnectionNamingTheSameClient()
    {
        // Arrange
        // Review 4, Medium 1: the package caches the client-secret grant under the endpoint, client and scopes only, so
        // a connection naming the same client with any secret got another connection's token from the shared cache.
        using var server = new TokenServer();
        using var services = CreateServices(allowPrivateNetwork: true);
        var endpoint = $"http://127.0.0.1:{server.Port}/token";
        var cancellationToken = TestContext.Current.CancellationToken;

        // Act
        using (var scope = services.CreateScope())
        {
            var tokens = scope.ServiceProvider.GetRequiredService<IOAuth2TokenService>();
            await tokens.AcquireTokenAsync(endpoint, "client", "right-secret", "read", cancellationToken);
            await tokens.AcquireTokenAsync(endpoint, "client", "right-secret", "read", cancellationToken);
        }

        using (var scope = services.CreateScope())
        {
            var tokens = scope.ServiceProvider.GetRequiredService<IOAuth2TokenService>();
            await tokens.AcquireTokenAsync(endpoint, "client", "wrong-secret", "read", cancellationToken);
        }

        // Assert
        // The same secret is answered from the cache; another secret asks the endpoint, which checks it.
        Assert.Equal(2, server.Requests.Length);
        Assert.Contains("client_secret=wrong-secret", server.Requests[1], StringComparison.Ordinal);
    }

    [Fact]
    public async Task APrivateKeyJwtToken_IsCachedForItsKey_NotForAnotherConnectionNamingTheSameClient()
    {
        // Arrange
        using var server = new TokenServer();
        using var services = CreateServices(allowPrivateNetwork: true);
        var endpoint = $"http://127.0.0.1:{server.Port}/token";
        var cancellationToken = TestContext.Current.CancellationToken;
        using var key = RSA.Create(2048);
        using var otherKey = RSA.Create(2048);

        // Act
        using (var scope = services.CreateScope())
        {
            var tokens = scope.ServiceProvider.GetRequiredService<IOAuth2TokenService>();
            await tokens.AcquireTokenWithPrivateKeyJwtAsync(endpoint, "client", key.ExportPkcs8PrivateKeyPem(), scopes: "read", cancellationToken: cancellationToken);
            await tokens.AcquireTokenWithPrivateKeyJwtAsync(endpoint, "client", key.ExportPkcs8PrivateKeyPem(), scopes: "read", cancellationToken: cancellationToken);
            await tokens.AcquireTokenWithPrivateKeyJwtAsync(endpoint, "client", otherKey.ExportPkcs8PrivateKeyPem(), scopes: "read", cancellationToken: cancellationToken);
        }

        // Assert
        Assert.Equal(2, server.Requests.Length);
    }

    [Theory]
    [InlineData("")]
    [InlineData("HTTP/1.1 200 OK\r\nContent-Type: application/json\r\nContent-Length: 100\r\n\r\n{\"access_token\":")]
    public async Task AnMtlsTokenRequest_ToAServerThatStopsAnswering_TimesOut(string answer)
    {
        // Arrange: the server takes the request and then sends nothing, or only the start of its answer.
        using var server = new TokenServer(_ => answer, stall: true);
        var time = new ManualTimeProvider(new TestClock());
        using var services = CreateServices(allowPrivateNetwork: true, time);
        using var scope = services.CreateScope();
        var tokens = scope.ServiceProvider.GetRequiredService<IOAuth2TokenService>();

        // Act
        var request = tokens.AcquireTokenWithMtlsAsync(
            $"http://127.0.0.1:{server.Port}/token",
            "client",
            CreateCertificate(),
            cancellationToken: TestContext.Current.CancellationToken);
        await server.Answered.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        var timersWhileWaiting = time.PendingTimers;
        await time.AdvanceAsync(TimeSpan.FromSeconds(100), () => Task.CompletedTask);

        // Assert: it ends as a timeout of the shared HTTP clients does, not as a call its caller cancelled.
        var exception = await Assert.ThrowsAsync<TaskCanceledException>(() => request.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken));
        Assert.IsType<TimeoutException>(exception.InnerException);
        Assert.Equal(1, timersWhileWaiting);
    }

    // The package registers its token service with TryAdd; the AI features then add their guards.
    private static ServiceProvider CreateServices(bool allowPrivateNetwork, TimeProvider timeProvider = null)
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddOptions();
        services.AddMemoryCache();
        services.AddSingleton(timeProvider ?? TimeProvider.System);
        services.Configure<AIEgressOptions>(options => options.AllowPrivateNetwork = allowPrivateNetwork);
        services.TryAddScoped<IOAuth2TokenService, DefaultOAuth2TokenService>();

        foreach (var name in AIEgress.GuardedClientNames)
        {
            services.AddHttpClient(name);
        }

        services.AddAIEgressGuards();

        return services.BuildServiceProvider();
    }

    private static byte[] CreateCertificate()
    {
        using var key = RSA.Create(2048);
        var request = new CertificateRequest("CN=mtls-client", key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        using var certificate = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddMinutes(-5), DateTimeOffset.UtcNow.AddHours(1));

        return certificate.Export(X509ContentType.Pfx);
    }

    // A token endpoint on this machine that keeps each request it receives.
    private sealed class TokenServer : IDisposable
    {
        private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
        private readonly CancellationTokenSource _stop = new();
        private readonly ConcurrentQueue<string> _requests = new();
        private readonly TaskCompletionSource _answered = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly bool _stall;

        public TokenServer(Func<string, string> respond = null, bool stall = false)
        {
            _stall = stall;

            const string Token = "{\"access_token\":\"issued-token\",\"expires_in\":3600}";

            respond ??= _ => $"HTTP/1.1 200 OK\r\nContent-Type: application/json\r\nContent-Length: {Token.Length}\r\nConnection: close\r\n\r\n{Token}";
            _listener.Start();
            _ = Task.Run(() => ServeAsync(respond), CancellationToken.None);
        }

        public int Port => ((IPEndPoint)_listener.LocalEndpoint).Port;

        public string[] Requests => _requests.ToArray();

        // Completes when the first request was read and what the server has to say was sent.
        public Task Answered => _answered.Task;

        public void Dispose()
        {
            _stop.Cancel();
            _listener.Stop();
            _stop.Dispose();
        }

        private async Task ServeAsync(Func<string, string> respond)
        {
            while (!_stop.IsCancellationRequested)
            {
                TcpClient client;

                try
                {
                    client = await _listener.AcceptTcpClientAsync(_stop.Token);
                }
                catch (Exception ex) when (ex is OperationCanceledException or ObjectDisposedException or SocketException)
                {
                    return;
                }

                using (client)
                {
                    var stream = client.GetStream();
                    var received = new StringBuilder();
                    var buffer = new byte[4096];

                    try
                    {
                        // The head, then the form body the Content-Length announces.
                        while (true)
                        {
                            var read = await stream.ReadAsync(buffer, _stop.Token);

                            if (read == 0)
                            {
                                break;
                            }

                            received.Append(Encoding.ASCII.GetString(buffer, 0, read));
                            var text = received.ToString();
                            var headEnd = text.IndexOf("\r\n\r\n", StringComparison.Ordinal);

                            if (headEnd >= 0 && text.Length - headEnd - 4 >= ContentLength(text[..headEnd]))
                            {
                                break;
                            }
                        }

                        _requests.Enqueue(received.ToString());

                        var response = Encoding.ASCII.GetBytes(respond(received.ToString()));
                        await stream.WriteAsync(response, _stop.Token);
                        _answered.TrySetResult();

                        if (_stall)
                        {
                            // The client sends nothing more, so this ends when it gives up or the server stops.
                            while (await stream.ReadAsync(buffer, _stop.Token) > 0)
                            {
                            }
                        }
                    }
                    catch (Exception ex) when (ex is OperationCanceledException or IOException or ObjectDisposedException)
                    {
                        return;
                    }
                }
            }
        }

        private static int ContentLength(string head)
        {
            foreach (var line in head.Split("\r\n"))
            {
                if (line.StartsWith("Content-Length:", StringComparison.OrdinalIgnoreCase) && int.TryParse(line["Content-Length:".Length..].Trim(), out var length))
                {
                    return length;
                }
            }

            return 0;
        }
    }
}
