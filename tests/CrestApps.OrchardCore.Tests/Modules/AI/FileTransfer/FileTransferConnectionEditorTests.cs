using CrestApps.Core;
using CrestApps.Core.AI.Ftp;
using CrestApps.Core.AI.Ftp.Models;
using CrestApps.Core.AI.Mcp.Models;
using CrestApps.Core.AI.Sftp;
using CrestApps.Core.AI.Sftp.Models;
using CrestApps.OrchardCore.AI.FileTransfer.Core.ViewModels;
using CrestApps.OrchardCore.AI.Mcp.Resources.Ftp.Drivers;
using CrestApps.OrchardCore.AI.Mcp.Resources.Sftp.Drivers;
using CrestApps.OrchardCore.Core.Security;
using CrestApps.OrchardCore.Tests.Doubles;
using CrestApps.OrchardCore.Tests.SigningKeys;
using CrestApps.OrchardCore.Tests.Taxation.Fakes;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Localization;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.Secrets;

namespace CrestApps.OrchardCore.Tests.Modules.AI.FileTransfer;

/// <summary>
/// The FTP and SFTP connection editors of the AI file sources and the MCP resources share one base each, so both
/// validate a connection the same way and keep a stored secret when the field comes back blank.
/// </summary>
public sealed class FileTransferConnectionEditorTests
{
    private const string Fingerprint = "SHA256:47DEQpj8HBSa+/TImW+5JCeuQeRkm5NMpJWZG3hSuFU";

    private readonly EphemeralDataProtectionProvider _dataProtectionProvider = new();

    [Fact]
    public async Task FtpResourceDriver_WhenThePasswordIsLeftBlank_ShouldKeepTheStoredOne()
    {
        // Arrange
        var stored = _dataProtectionProvider.CreateProtector(FtpResourceConstants.DataProtectionPurpose).Protect("secret");
        var resource = new McpResource { Source = FtpResourceConstants.Type };
        resource.Put(new FtpConnectionMetadata { Host = "ftp.example.com", Password = stored });

        var driver = new FtpResourceDisplayDriver(SecretServices.Create(_dataProtectionProvider), new PassThroughLocalizer<FtpResourceDisplayDriver>());
        var context = CreateContext(new FtpConnectionFieldsViewModel { Host = " ftp.example.com ", Port = 21 });

        // Act
        await driver.UpdateAsync(resource, context);

        // Assert
        Assert.True(context.Updater.ModelState.IsValid);
        var connection = resource.GetOrCreate<FtpConnectionMetadata>();
        Assert.Equal("ftp.example.com", connection.Host);
        Assert.Equal(stored, connection.Password);
    }

    [Theory]
    [InlineData("FTP.example.com", 21, "deploy", true, "stored")]
    [InlineData("evil.example.net", 21, "deploy", false, null)]
    [InlineData("ftp.example.com", 2121, "deploy", false, null)]
    [InlineData("evil.example.net", 21, null, true, null)]
    public async Task FtpResourceDriver_WhenTheServerChanges_ShouldNotSendTheStoredPasswordThere(string host, int port, string username, bool saves, string password)
    {
        // Arrange
        var resource = new McpResource { Source = FtpResourceConstants.Type };
        resource.Put(new FtpConnectionMetadata { Host = "ftp.example.com", Username = "deploy", Password = "stored" });
        var driver = new FtpResourceDisplayDriver(SecretServices.Create(_dataProtectionProvider), new PassThroughLocalizer<FtpResourceDisplayDriver>());
        var context = CreateContext(new FtpConnectionFieldsViewModel { Host = host, Port = port, Username = username });

        // Act
        await driver.UpdateAsync(resource, context);

        // Assert
        Assert.Equal(saves, context.Updater.ModelState.IsValid);
        Assert.Equal(password, resource.GetOrCreate<FtpConnectionMetadata>().Password);
    }

    [Theory]
    [InlineData("sftp.example.com", true)]
    [InlineData("evil.example.net", false)]
    public async Task SftpResourceDriver_WhenTheServerChanges_ShouldAskForTheSecretsAgain(string host, bool saves)
    {
        // Arrange
        var resource = new McpResource { Source = SftpResourceConstants.Type };
        resource.Put(new SftpConnectionMetadata { Host = "sftp.example.com", HostKeyFingerprint = Fingerprint, Username = "deploy", PrivateKey = "stored-key", Passphrase = "stored-passphrase" });
        var driver = new SftpResourceDisplayDriver(SecretServices.Create(_dataProtectionProvider), new PassThroughLocalizer<SftpResourceDisplayDriver>());
        var context = CreateContext(new SftpConnectionFieldsViewModel { Host = host, Username = "deploy", HostKeyFingerprint = Fingerprint });

        // Act
        await driver.UpdateAsync(resource, context);

        // Assert
        var connection = resource.GetOrCreate<SftpConnectionMetadata>();
        Assert.Equal(saves, context.Updater.ModelState.IsValid);
        Assert.Equal(saves ? "stored-key" : null, connection.PrivateKey);
        Assert.Equal(saves ? "stored-passphrase" : null, connection.Passphrase);
    }

    [Fact]
    public async Task FtpResourceDriver_WhenThePortIsOutOfRange_ShouldReportIt()
    {
        // Arrange
        var resource = new McpResource { Source = FtpResourceConstants.Type };
        var driver = new FtpResourceDisplayDriver(SecretServices.Create(_dataProtectionProvider), new PassThroughLocalizer<FtpResourceDisplayDriver>());
        var context = CreateContext(new FtpConnectionFieldsViewModel { Host = "ftp.example.com", Port = 70000 });

        // Act
        await driver.UpdateAsync(resource, context);

        // Assert
        Assert.False(context.Updater.ModelState.IsValid);
        Assert.True(context.Updater.ModelState.ContainsKey(nameof(FtpConnectionFieldsViewModel.Port)));
    }

    [Fact]
    public async Task SftpResourceDriver_WhenANewPasswordIsPosted_ShouldProtectIt()
    {
        // Arrange
        var resource = new McpResource { Source = SftpResourceConstants.Type };
        var driver = new SftpResourceDisplayDriver(SecretServices.Create(_dataProtectionProvider), new PassThroughLocalizer<SftpResourceDisplayDriver>());
        var context = CreateContext(new SftpConnectionFieldsViewModel { Host = "sftp.example.com", HostKeyFingerprint = $" {Fingerprint} ", Username = "deploy", Password = new SecretInputViewModel { Value = "  s3cret " } });

        // Act
        await driver.UpdateAsync(resource, context);

        // Assert
        Assert.True(context.Updater.ModelState.IsValid);
        var connection = resource.GetOrCreate<SftpConnectionMetadata>();
        Assert.Equal(Fingerprint, connection.HostKeyFingerprint);
        Assert.Equal("s3cret", _dataProtectionProvider.CreateProtector(SftpResourceConstants.DataProtectionPurpose).Unprotect(connection.Password));
    }

    [Fact]
    public async Task SftpResourceDriver_WhenNoPasswordOrKeyIsStored_ShouldAskForOne()
    {
        // Arrange
        var resource = new McpResource { Source = SftpResourceConstants.Type };
        var driver = new SftpResourceDisplayDriver(SecretServices.Create(_dataProtectionProvider), new PassThroughLocalizer<SftpResourceDisplayDriver>());
        var context = CreateContext(new SftpConnectionFieldsViewModel { Host = "sftp.example.com", HostKeyFingerprint = $" {Fingerprint} ", Username = "deploy" });

        // Act
        await driver.UpdateAsync(resource, context);

        // Assert
        Assert.True(context.Updater.ModelState.ContainsKey(nameof(SftpConnectionFieldsViewModel.Password)));
    }

    // CrestApps.Core refuses an SFTP connection without one, so saving it would only postpone the error.
    [Fact]
    public async Task SftpResourceDriver_WithoutAHostKeyFingerprint_ShouldAskForOne()
    {
        // Arrange
        var resource = new McpResource { Source = SftpResourceConstants.Type };
        var driver = new SftpResourceDisplayDriver(SecretServices.Create(_dataProtectionProvider), new PassThroughLocalizer<SftpResourceDisplayDriver>());
        var context = CreateContext(new SftpConnectionFieldsViewModel { Host = "sftp.example.com", Username = "deploy", Password = new SecretInputViewModel { Value = "s3cret" } });

        // Act
        await driver.UpdateAsync(resource, context);

        // Assert
        Assert.Equal([nameof(SftpConnectionFieldsViewModel.HostKeyFingerprint)], context.Updater.ModelState.Where(entry => entry.Value.Errors.Count > 0).Select(entry => entry.Key));
    }

    // An SFTP login needs a password or a key, and a secret is a password too.
    [Fact]
    public async Task SftpResourceDriver_WhenASecretIsChosen_ShouldStoreItsName()
    {
        // Arrange
        var secrets = new InMemorySecretManager();
        await secrets.SaveSecretAsync("Sftp.Password", new TextSecret { Text = "s3cret" });
        var resource = new McpResource { Source = SftpResourceConstants.Type };
        var driver = new SftpResourceDisplayDriver(SecretServices.Create(_dataProtectionProvider, secrets), new PassThroughLocalizer<SftpResourceDisplayDriver>());
        var context = CreateContext(new SftpConnectionFieldsViewModel
        {
            Host = "sftp.example.com",
            HostKeyFingerprint = Fingerprint,
            Username = "deploy",
            Password = new SecretInputViewModel { Source = SecretInputSource.Secret, SecretName = "Sftp.Password" },
        });

        // Act
        await driver.UpdateAsync(resource, context);

        // Assert
        Assert.True(context.Updater.ModelState.IsValid);
        Assert.Null(resource.GetOrCreate<SftpConnectionMetadata>().Password);
        Assert.Equal("Sftp.Password", resource.GetStoredSecret(nameof(SftpConnectionMetadata.Password), null).SecretName);
    }

    private static UpdateEditorContext CreateContext(object submitted)
        => new(null, string.Empty, false, string.Empty, null, null, new FakeUpdateModel(submitted));

    private sealed class PassThroughLocalizer<T> : IStringLocalizer<T>
    {
        public LocalizedString this[string name] => new(name, name);

        public LocalizedString this[string name, params object[] arguments] => new(name, string.Format(name, arguments));

        public IEnumerable<LocalizedString> GetAllStrings(bool includeParentCultures) => [];
    }
}
