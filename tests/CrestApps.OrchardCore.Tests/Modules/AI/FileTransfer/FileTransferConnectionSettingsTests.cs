using CrestApps.Core;
using CrestApps.Core.AI.Ftp;
using CrestApps.Core.AI.Ftp.Models;
using CrestApps.Core.AI.Mcp.Models;
using CrestApps.Core.AI.Models;
using CrestApps.Core.AI.Sftp;
using CrestApps.Core.AI.Sftp.Models;
using CrestApps.OrchardCore.AI.FileSources.Sftp.Drivers;
using CrestApps.OrchardCore.AI.FileSources.Sftp.ViewModels;
using CrestApps.OrchardCore.AI.FileTransfer.Core;
using CrestApps.OrchardCore.AI.FileTransfer.Core.ViewModels;
using CrestApps.OrchardCore.AI.Mcp.Resources.Ftp.Drivers;
using CrestApps.OrchardCore.AI.Mcp.Resources.Sftp.Drivers;
using CrestApps.OrchardCore.Tests.Doubles;
using CrestApps.OrchardCore.Tests.Taxation.Fakes;
using CrestApps.OrchardCore.Tests.Telephony.Doubles;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Options;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.Secrets;

namespace CrestApps.OrchardCore.Tests.Modules.AI.FileTransfer;

/// <summary>
/// Saving an FTP or SFTP connection in the admin keeps the settings its form does not show, and an SFTP connection is
/// saved only with the host key fingerprint it needs to connect.
/// </summary>
public sealed class FileTransferConnectionSettingsTests
{
    private const string Fingerprint = "SHA256:47DEQpj8HBSa+/TImW+5JCeuQeRkm5NMpJWZG3hSuFU";
    private const string OtherFingerprint = "SHA256:n4bQgYhMfWWaL+qgxVrQFaO/TxsrC4Is0V1sFbDwCgg";

    private readonly EphemeralDataProtectionProvider _dataProtectionProvider = new();

    [Fact]
    public async Task FtpResource_KeepsTheLimitsTheFormDoesNotShow()
    {
        // Arrange
        var resource = new McpResource { Source = FtpResourceConstants.Type };
        resource.Put(new FtpConnectionMetadata { Host = "ftp.example.com", MaxResourceBytes = 1000, MaxFileBytes = 2000 });
        var driver = new FtpResourceDisplayDriver(SecretServices.Create(_dataProtectionProvider), new PassThroughStringLocalizer<FtpResourceDisplayDriver>(), Options.Create(new FileTransferHostOptions()));
        var context = CreateContext(new FtpConnectionFieldsViewModel { Host = "ftp.example.com", Port = 2121 });

        // Act
        await driver.UpdateAsync(resource, context);

        // Assert
        var connection = resource.GetOrCreate<FtpConnectionMetadata>();
        Assert.True(context.Updater.ModelState.IsValid);
        Assert.Equal(2121, connection.Port);
        Assert.Equal(1000, connection.MaxResourceBytes);
        Assert.Equal(2000, connection.MaxFileBytes);
    }

    [Fact]
    public async Task SftpResource_KeepsTheLimitsAndThePostedFingerprint()
    {
        // Arrange
        var resource = new McpResource { Source = SftpResourceConstants.Type };
        resource.Put(CreateStoredConnection());

        // Act
        var context = await SaveResourceAsync(resource, "sftp.example.com", $" {Fingerprint} ");

        // Assert
        var connection = resource.GetOrCreate<SftpConnectionMetadata>();
        Assert.True(context.Updater.ModelState.IsValid);
        Assert.Equal(Fingerprint, connection.HostKeyFingerprint);
        Assert.Equal("stored-password", connection.Password);
        Assert.Equal(1000, connection.MaxResourceBytes);
        Assert.Equal(2000, connection.MaxFileBytes);
    }

    [Fact]
    public async Task SftpFileSource_KeepsTheLimitsAndSavesTheFingerprint()
    {
        // Arrange
        var fileSource = new FileSource { Source = SftpIngestionConnector.ConnectorName };
        fileSource.Put(CreateStoredConnection());
        var driver = new SftpFileSourceDisplayDriver(SecretServices.Create(_dataProtectionProvider), new PassThroughStringLocalizer<SftpFileSourceDisplayDriver>());
        var context = CreateContext(new SftpFileSourceViewModel { Host = "sftp.example.com", Username = "deploy", HostKeyFingerprint = OtherFingerprint, Password = new SecretInputViewModel { Value = "entered-again" } });

        // Act
        await driver.UpdateAsync(fileSource, context);

        // Assert
        var connection = fileSource.GetOrCreate<SftpConnectionMetadata>();
        Assert.True(context.Updater.ModelState.IsValid);
        Assert.Equal(OtherFingerprint, connection.HostKeyFingerprint);
        Assert.Equal(1000, connection.MaxResourceBytes);
        Assert.Equal(2000, connection.MaxFileBytes);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("  ")]
    [InlineData("SHA256:")]
    [InlineData("SHA256:too-short")]
    [InlineData("SHA256:d41d8cd98f00b204e9800998ecf8427e")]
    [InlineData("MD5:47DEQpj8HBSa+/TImW+5JCeuQeRkm5NMpJWZG3hSuFU")]
    [InlineData("256 SHA256:47DEQpj8HBSa+/TImW+5JCeuQeRkm5NMpJWZG3hSuFU sftp.example.com (ED25519)")]
    public async Task SftpResource_WithoutAFingerprintAServerCanMatch_IsRefused(string fingerprint)
    {
        // Arrange
        var resource = new McpResource { Source = SftpResourceConstants.Type };
        resource.Put(CreateStoredConnection());

        // Act
        var context = await SaveResourceAsync(resource, "sftp.example.com", fingerprint);

        // Assert: the message says how to get it.
        var error = Assert.Single(context.Updater.ModelState[nameof(SftpConnectionFieldsViewModel.HostKeyFingerprint)].Errors);
        Assert.Contains("ssh-keyscan", error.ErrorMessage, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(Fingerprint)]
    [InlineData(Fingerprint + "=")]
    [InlineData("sha256:47DEQpj8HBSa+/TImW+5JCeuQeRkm5NMpJWZG3hSuFU")]
    [InlineData("47DEQpj8HBSa+/TImW+5JCeuQeRkm5NMpJWZG3hSuFU")]
    [InlineData("MD5:d4:1d:8c:d9:8f:00:b2:04:e9:80:09:98:ec:f8:42:7e")]
    [InlineData("d41d8cd98f00b204e9800998ecf8427e")]
    [InlineData(Fingerprint + ", " + OtherFingerprint)]
    public async Task SftpResource_AcceptsEveryFormTheConnectionCanMatch(string fingerprint)
    {
        // Arrange: another fingerprint would ask for the password again.
        var resource = new McpResource { Source = SftpResourceConstants.Type };
        var stored = CreateStoredConnection();
        stored.HostKeyFingerprint = fingerprint;
        resource.Put(stored);

        // Act
        var context = await SaveResourceAsync(resource, "sftp.example.com", fingerprint);

        // Assert
        Assert.True(context.Updater.ModelState.IsValid);
        Assert.Equal(fingerprint, resource.GetOrCreate<SftpConnectionMetadata>().HostKeyFingerprint);
    }

    [Fact]
    public async Task SftpResource_MovedWithoutItsFingerprint_DoesNotKeepTheOldOne()
    {
        // Arrange
        var resource = new McpResource { Source = SftpResourceConstants.Type };
        resource.Put(CreateStoredConnection());

        // Act
        var context = await SaveResourceAsync(resource, "other.example.net", fingerprint: null);

        // Assert
        Assert.False(context.Updater.ModelState.IsValid);
        var connection = resource.GetOrCreate<SftpConnectionMetadata>();
        Assert.True(context.Updater.ModelState.TryGetValue(nameof(SftpConnectionFieldsViewModel.HostKeyFingerprint), out var entry) && entry.Errors.Count > 0);

        // The old fingerprint is only ever beside the old server.
        Assert.Equal("sftp.example.com", connection.Host);
        Assert.Equal(Fingerprint, connection.HostKeyFingerprint);
    }

    private async Task<UpdateEditorContext> SaveResourceAsync(McpResource resource, string host, string fingerprint)
    {
        var driver = new SftpResourceDisplayDriver(SecretServices.Create(_dataProtectionProvider), new PassThroughStringLocalizer<SftpResourceDisplayDriver>());
        var context = CreateContext(new SftpConnectionFieldsViewModel { Host = host, Username = "deploy", HostKeyFingerprint = fingerprint });

        await driver.UpdateAsync(resource, context);

        return context;
    }

    private static SftpConnectionMetadata CreateStoredConnection()
    {
        return new SftpConnectionMetadata
        {
            Host = "sftp.example.com",
            Username = "deploy",
            Password = "stored-password",
            HostKeyFingerprint = Fingerprint,
            MaxResourceBytes = 1000,
            MaxFileBytes = 2000,
        };
    }

    private static UpdateEditorContext CreateContext(object submitted)
        => new(null, string.Empty, false, string.Empty, null, null, new FakeUpdateModel(submitted));
}
