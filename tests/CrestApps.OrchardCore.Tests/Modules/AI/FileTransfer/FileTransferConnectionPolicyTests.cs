using System.Net;
using System.Net.Sockets;
using CrestApps.Core;
using CrestApps.Core.AI.Ftp;
using CrestApps.Core.AI.Ftp.Models;
using CrestApps.Core.AI.Mcp;
using CrestApps.Core.AI.Mcp.Models;
using CrestApps.Core.AI.Models;
using CrestApps.Core.AI.Sftp;
using CrestApps.Core.AI.Sftp.Models;
using CrestApps.OrchardCore.Tests.Telephony.Doubles;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using OrchardCore.Environment.Shell.Configuration;

namespace CrestApps.OrchardCore.Tests.Modules.AI.FileTransfer;

/// <summary>
/// SEC-A19: a connection saved without the editor, by a recipe, a deployment or before the setting existed, is held to
/// the same rules when it connects. An SFTP connection with no host key fingerprint is refused before it opens a socket,
/// and an FTP connection set to accept any certificate is refused unless the host allows it in the same
/// <c>CrestApps_AI:FileTransfer</c> settings the editors read. The servers here are on this machine, which the tests'
/// configuration allows (<c>AllowPrivateNetwork</c>), so only the rule under test can refuse the connection.
/// </summary>
public sealed class FileTransferConnectionPolicyTests
{
    private readonly EphemeralDataProtectionProvider _protection = new();

    [Fact]
    public async Task SftpFileSource_WithoutAHostKeyFingerprint_IsRefusedBeforeItConnects()
    {
        using var server = new CountingServer();
        await using var services = Services(new CrestApps.OrchardCore.AI.FileSources.Sftp.Startup());
        await using var scope = services.CreateAsyncScope();
        // The connector logs a failed listing and answers with an error, so the client it builds is checked here.
        var clientFactory = scope.ServiceProvider.GetRequiredService<SftpRemoteFileClientFactory>();

        // As a recipe step or an older version stored it: no fingerprint.
        var source = new FileSource { ItemId = "fs-sftp", Source = SftpIngestionConnector.ConnectorName, DisplayText = "Share" };
        source.Put(new SftpConnectionMetadata { Host = "127.0.0.1", Port = server.Port, Username = "deploy", Password = Protect(SftpResourceConstants.DataProtectionPurpose) });

        var exception = await Assert.ThrowsAnyAsync<Exception>(() => clientFactory.CreateAsync(source, TestContext.Current.CancellationToken));

        Assert.Contains("host key fingerprint is required", exception.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(0, server.Accepted);
    }

    [Fact]
    public async Task SftpResource_WithoutAHostKeyFingerprint_IsRefusedBeforeItConnects()
    {
        using var server = new CountingServer();
        var services = new ServiceCollection();
        AddCommon(services, allowAnyFtpCertificate: false);
        new CrestApps.OrchardCore.AI.Mcp.Resources.Sftp.Startup(new PassThroughStringLocalizer<CrestApps.OrchardCore.AI.Mcp.Resources.Sftp.Startup>()).ConfigureServices(services);
        await using var provider = services.BuildServiceProvider();
        await using var scope = provider.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredKeyedService<IMcpResourceTypeHandler>(SftpResourceConstants.Type);

        var resource = new McpResource { ItemId = "res-1", Source = SftpResourceConstants.Type, Resource = new ModelContextProtocol.Protocol.Resource { Uri = "sftp://x/{path}", Name = "x" } };
        resource.Put(new SftpConnectionMetadata { Host = "127.0.0.1", Port = server.Port, Username = "deploy", Password = Protect(SftpResourceConstants.DataProtectionPurpose) });

        // The handler answers the MCP client with the reason rather than throwing.
        var result = await handler.ReadAsync(resource, new Dictionary<string, string> { ["path"] = "a.txt" }, TestContext.Current.CancellationToken);

        var content = Assert.IsType<ModelContextProtocol.Protocol.TextResourceContents>(Assert.Single(result.Contents));
        Assert.Contains("host key fingerprint is required", content.Text, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(0, server.Accepted);
    }

    [Fact]
    public async Task FtpFileSource_AcceptingAnyCertificate_IsRefusedWhenItConnects_UnlessTheHostAllowsIt()
    {
        using var refusedServer = new CountingServer();
        var refused = await DiscoverFtpAsync(refusedServer.Port, allowAnyFtpCertificate: false);

        using var allowedServer = new CountingServer();
        var allowed = await DiscoverFtpAsync(allowedServer.Port, allowAnyFtpCertificate: true);

        Assert.Contains(FtpOptions.AnyCertificateNotAllowedMessage, refused.Message, StringComparison.Ordinal);
        Assert.Equal(0, refusedServer.Accepted);

        // With the host's permission the client goes on to connect; the test server closes the connection.
        Assert.DoesNotContain(FtpOptions.AnyCertificateNotAllowedMessage, allowed?.Message ?? string.Empty, StringComparison.Ordinal);
        Assert.True(allowedServer.Accepted > 0);
    }

    private async Task<Exception> DiscoverFtpAsync(int port, bool allowAnyFtpCertificate)
    {
        await using var services = Services(new CrestApps.OrchardCore.AI.FileSources.Ftp.Startup(), allowAnyFtpCertificate);
        await using var scope = services.CreateAsyncScope();
        var clientFactory = scope.ServiceProvider.GetRequiredService<FtpRemoteFileClientFactory>();

        // As a recipe step stores it: the editor's any-certificate check never ran.
        var source = new FileSource { ItemId = "fs-ftp", Source = FtpIngestionConnector.ConnectorName, DisplayText = "Share" };
        source.Put(new FtpConnectionMetadata
        {
            Host = "127.0.0.1",
            Port = port,
            Username = "deploy",
            Password = Protect(FtpResourceConstants.DataProtectionPurpose),
            EncryptionMode = "Explicit",
            ValidateAnyCertificate = true,
            ConnectTimeout = 2,
            RetryAttempts = 1,
        });

        try
        {
            await using var client = await clientFactory.CreateAsync(source, TestContext.Current.CancellationToken);

            return null;
        }
        catch (Exception ex)
        {
            return ex;
        }
    }

    private string Protect(string purpose)
        => _protection.CreateProtector(purpose).Protect("s3cret");

    private ServiceProvider Services(global::OrchardCore.Modules.StartupBase startup, bool allowAnyFtpCertificate = false)
    {
        var services = new ServiceCollection();
        AddCommon(services, allowAnyFtpCertificate);
        startup.ConfigureServices(services);

        return services.BuildServiceProvider();
    }

    private void AddCommon(IServiceCollection services, bool allowAnyFtpCertificate)
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string>
            {
                ["CrestApps_AI:FileTransfer:AllowPrivateNetwork"] = "true",
                ["CrestApps_AI:FileTransfer:AllowAnyFtpCertificate"] = allowAnyFtpCertificate ? "true" : "false",
            })
            .Build();

        services.AddOptions();
        services.AddLogging();
        services.AddSingleton<ILoggerFactory>(NullLoggerFactory.Instance);
        services.AddSingleton<IDataProtectionProvider>(_protection);
        services.AddSingleton(typeof(IStringLocalizer<>), typeof(PassThroughStringLocalizer<>));
        services.AddSingleton<IShellConfiguration>(new ShellConfiguration(configuration));
    }

    // Counts the connections made to it on this machine, and closes each.
    private sealed class CountingServer : IDisposable
    {
        private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
        private readonly CancellationTokenSource _stop = new();
        private int _accepted;

        public CountingServer()
        {
            _listener.Start();
            _ = Task.Run(AcceptAsync, CancellationToken.None);
        }

        public int Port => ((IPEndPoint)_listener.LocalEndpoint).Port;

        public int Accepted => Volatile.Read(ref _accepted);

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
                try
                {
                    using var client = await _listener.AcceptTcpClientAsync(_stop.Token);
                    Interlocked.Increment(ref _accepted);
                }
                catch (Exception ex) when (ex is OperationCanceledException or ObjectDisposedException or SocketException)
                {
                    return;
                }
            }
        }
    }
}
