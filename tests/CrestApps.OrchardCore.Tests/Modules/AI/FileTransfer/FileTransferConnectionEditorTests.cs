using CrestApps.Core;
using CrestApps.Core.AI.Ftp;
using CrestApps.Core.AI.Ftp.Models;
using CrestApps.Core.AI.Mcp.Models;
using CrestApps.Core.AI.Models;
using CrestApps.Core.AI.Sftp;
using CrestApps.Core.AI.Sftp.Models;
using CrestApps.OrchardCore.AI.FileSources.Ftp.Drivers;
using CrestApps.OrchardCore.AI.FileSources.Ftp.ViewModels;
using CrestApps.OrchardCore.AI.FileSources.Sftp.Drivers;
using CrestApps.OrchardCore.AI.FileSources.Sftp.ViewModels;
using CrestApps.OrchardCore.AI.FileTransfer.Core;
using CrestApps.OrchardCore.AI.FileTransfer.Core.ViewModels;
using CrestApps.OrchardCore.AI.Mcp.Resources.Ftp.Drivers;
using CrestApps.OrchardCore.AI.Mcp.Resources.Sftp.Drivers;
using CrestApps.OrchardCore.Core.Security;
using CrestApps.OrchardCore.Tests.Doubles;
using CrestApps.OrchardCore.Tests.SigningKeys;
using CrestApps.OrchardCore.Tests.Taxation.Fakes;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Options;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.Secrets;

namespace CrestApps.OrchardCore.Tests.Modules.AI.FileTransfer;

/// <summary>
/// The FTP and SFTP connection editors of the AI file sources and the MCP resources share one base each, so both
/// validate a connection the same way and keep a stored secret when the field comes back blank and the server is the same.
/// </summary>
public sealed class FileTransferConnectionEditorTests
{
    private const string Fingerprint = "SHA256:47DEQpj8HBSa+/TImW+5JCeuQeRkm5NMpJWZG3hSuFU";

    // The tests of the stored password connect without TLS or accept any certificate, which the host has to allow.
    private static readonly IOptions<FileTransferHostOptions> _permissiveHost = Options.Create(new FileTransferHostOptions { AllowUnencryptedFtp = true, AllowAnyFtpCertificate = true });

    private readonly EphemeralDataProtectionProvider _dataProtectionProvider = new();

    [Fact]
    public async Task FtpResourceDriver_WhenThePasswordIsLeftBlank_ShouldKeepTheStoredOne()
    {
        // Arrange
        var stored = _dataProtectionProvider.CreateProtector(FtpResourceConstants.DataProtectionPurpose).Protect("secret");
        var resource = new McpResource { Source = FtpResourceConstants.Type };
        resource.Put(new FtpConnectionMetadata { Host = "FTP.example.com", Password = stored });

        var driver = new FtpResourceDisplayDriver(SecretServices.Create(_dataProtectionProvider), new PassThroughLocalizer<FtpResourceDisplayDriver>(), Options.Create(new FileTransferHostOptions()));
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
    [InlineData("evil.example.net", 21, "deploy", false, "stored")]
    [InlineData("ftp.example.com", 2121, "deploy", false, "stored")]
    [InlineData("evil.example.net", 21, null, true, null)]
    public async Task FtpResourceDriver_WhenTheServerChanges_ShouldNotSendTheStoredPasswordThere(string host, int port, string username, bool saves, string password)
    {
        // Arrange
        var resource = new McpResource { Source = FtpResourceConstants.Type };
        resource.Put(new FtpConnectionMetadata { Host = "ftp.example.com", Username = "deploy", Password = "stored" });
        var driver = new FtpResourceDisplayDriver(SecretServices.Create(_dataProtectionProvider), new PassThroughLocalizer<FtpResourceDisplayDriver>(), _permissiveHost);
        var context = CreateContext(new FtpConnectionFieldsViewModel { Host = host, Port = port, Username = username });

        // Act
        await driver.UpdateAsync(resource, context);

        // Assert
        Assert.Equal(saves, context.Updater.ModelState.IsValid);
        var connection = resource.GetOrCreate<FtpConnectionMetadata>();
        Assert.Equal(password, connection.Password);

        // The stored password is only ever beside the server it was entered for.
        Assert.Equal(password is null, connection.Host == "evil.example.net");
        Assert.NotEqual(2121, connection.Port);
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
        Assert.Equal("sftp.example.com", connection.Host);
        Assert.Equal("stored-key", connection.PrivateKey);
        Assert.Equal("stored-passphrase", connection.Passphrase);
    }

    [Fact]
    public async Task FtpResourceDriver_WhenThePortIsOutOfRange_ShouldReportIt()
    {
        // Arrange
        var resource = new McpResource { Source = FtpResourceConstants.Type };
        var driver = new FtpResourceDisplayDriver(SecretServices.Create(_dataProtectionProvider), new PassThroughLocalizer<FtpResourceDisplayDriver>(), Options.Create(new FileTransferHostOptions()));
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

    [Theory]
    [InlineData("SHA256:not-a-fingerprint")]
    [InlineData("MD5:16:27:ac:a5:76:28:2d:36:63:1b:56:4d:eb:df")]
    [InlineData("SHA256:+DiY3wvvV6TuJJhbpZisF/zLDA0zPMSvHdkr4UvCOqU, typo")]
    public async Task SftpResourceDriver_WithAnInvalidHostKeyFingerprint_ShouldReportIt(string fingerprint)
    {
        // Arrange
        var resource = new McpResource { Source = SftpResourceConstants.Type };
        var driver = new SftpResourceDisplayDriver(SecretServices.Create(_dataProtectionProvider), new PassThroughLocalizer<SftpResourceDisplayDriver>());
        var context = CreateContext(new SftpConnectionFieldsViewModel { Host = "sftp.example.com", Username = "deploy", Password = new SecretInputViewModel { Value = "s3cret" }, HostKeyFingerprint = fingerprint });

        // Act
        await driver.UpdateAsync(resource, context);

        // Assert
        Assert.True(context.Updater.ModelState.ContainsKey(nameof(SftpConnectionFieldsViewModel.HostKeyFingerprint)));
    }

    /// <summary>
    /// MD7 (fix verification, round 6): the field took only a SHA-256 fingerprint, while the client also trusts an MD5
    /// fingerprint and several in one field. The editor refused <c>MD5:16:27:...</c>; it now stores every form the client
    /// matches, as it was entered.
    /// </summary>
    [Theory]
    [InlineData("SHA256:+DiY3wvvV6TuJJhbpZisF/zLDA0zPMSvHdkr4UvCOqU")]
    [InlineData(" +DiY3wvvV6TuJJhbpZisF/zLDA0zPMSvHdkr4UvCOqU= ")]
    [InlineData("MD5:16:27:ac:a5:76:28:2d:36:63:1b:56:4d:eb:df:a6:48")]
    [InlineData("1627aca576282d36631b564debdfa648")]
    [InlineData("SHA256:nThbg6kXUpJWGl7E1IGOCspRomTxdCARLviKw6E5SY8, SHA256:+DiY3wvvV6TuJJhbpZisF/zLDA0zPMSvHdkr4UvCOqU")]
    public async Task SftpResourceDriver_StoresTheFingerprint_SoThePackagesClientTrustsThatServer(string posted)
    {
        // Arrange
        var resource = new McpResource { Source = SftpResourceConstants.Type };
        var driver = new SftpResourceDisplayDriver(SecretServices.Create(_dataProtectionProvider), new PassThroughLocalizer<SftpResourceDisplayDriver>());
        var context = CreateContext(new SftpConnectionFieldsViewModel { Host = "sftp.example.com", Username = "deploy", Password = new SecretInputViewModel { Value = "s3cret" }, HostKeyFingerprint = posted });

        // Act
        await driver.UpdateAsync(resource, context);

        // Assert: CrestApps.Core's own check trusts the server that shows this key, and no other.
        Assert.True(context.Updater.ModelState.IsValid);
        var stored = resource.GetOrCreate<SftpConnectionMetadata>().HostKeyFingerprint;
        Assert.Equal(posted.Trim(), stored);
        Assert.True(SftpHostKeys.Matches(stored, "+DiY3wvvV6TuJJhbpZisF/zLDA0zPMSvHdkr4UvCOqU", Convert.FromHexString("1627aca576282d36631b564debdfa648")));
        Assert.False(SftpHostKeys.Matches(stored, "47DEQpj8HBSa+/TImW+5JCeuQeRkm5NMpJWZG3hSuFU", Convert.FromHexString("00112233445566778899aabbccddeeff")));
    }

    /// <summary>
    /// MD7 (fix verification): the FTP client refuses a connection that sends a user name without TLS unless the host
    /// allows it, so the editor refuses it too instead of saving a connection that can never connect.
    /// </summary>
    [Theory]
    [InlineData("None", false, true)]
    [InlineData("Auto", false, true)]
    [InlineData("Explicit", false, false)]
    [InlineData("None", true, false)]
    public async Task FtpResourceDriver_AUserNameWithoutTls_IsRefusedUnlessTheHostAllowsIt(string encryptionMode, bool allowUnencrypted, bool refused)
    {
        // Arrange
        var resource = new McpResource { Source = FtpResourceConstants.Type };
        var driver = new FtpResourceDisplayDriver(SecretServices.Create(_dataProtectionProvider), new PassThroughLocalizer<FtpResourceDisplayDriver>(), Options.Create(new FileTransferHostOptions { AllowUnencryptedFtp = allowUnencrypted }));
        var context = CreateContext(new FtpConnectionFieldsViewModel { Host = "ftp.example.com", Port = 21, Username = "deploy", EncryptionMode = encryptionMode });

        // Act
        await driver.UpdateAsync(resource, context);

        // Assert
        Assert.Equal(refused, context.Updater.ModelState.ContainsKey(nameof(FtpConnectionFieldsViewModel.EncryptionMode)));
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

    // The stored password was entered for one server. Saving another one must not have it sent there.
    [Theory]
    [InlineData("evil.example.com", null)]
    [InlineData("ftp.example.com", 2121)]
    public async Task FtpDrivers_WhenTheServerChangesAndThePasswordIsBlank_ShouldAskForIt(string host, int? port)
    {
        // Arrange
        var stored = Protect(FtpResourceConstants.DataProtectionPurpose, "secret");
        var resource = new McpResource { Source = FtpResourceConstants.Type };
        var fileSource = new FileSource { Source = FtpIngestionConnector.ConnectorName };
        resource.Put(new FtpConnectionMetadata { Host = "ftp.example.com", Password = stored });
        fileSource.Put(new FtpConnectionMetadata { Host = "ftp.example.com", Password = stored });

        var resourceContext = CreateContext(new FtpConnectionFieldsViewModel { Host = host, Port = port, Username = "deploy", Password = new SecretInputViewModel() });
        var fileSourceContext = CreateContext(new FtpFileSourceViewModel { Host = host, Port = port, Username = "deploy", Password = new SecretInputViewModel() });

        // Act
        await CreateFtpDriver().UpdateAsync(resource, resourceContext);
        await new FtpFileSourceDisplayDriver(SecretServices.Create(_dataProtectionProvider), new PassThroughLocalizer<FtpFileSourceDisplayDriver>(), _permissiveHost).UpdateAsync(fileSource, fileSourceContext);

        // Assert: refused on the password, and the record still points at the server the password is for.
        Assert.Equal([nameof(FtpConnectionFieldsViewModel.Password)], ErrorKeys(resourceContext));
        Assert.Equal([nameof(FtpConnectionFieldsViewModel.Password)], ErrorKeys(fileSourceContext));
        Assert.Equal("ftp.example.com", resource.GetOrCreate<FtpConnectionMetadata>().Host);
        Assert.Equal("ftp.example.com", fileSource.GetOrCreate<FtpConnectionMetadata>().Host);
    }

    // Whoever weakens the connection, or accepts another host key, could read the password or answer in the server's place.
    [Theory]
    [InlineData("Explicit", false, true)]
    [InlineData("None", false, false)]
    [InlineData("Explicit", true, false)]
    public async Task FtpResourceDriver_WhenTheConnectionIsLessProtected_ShouldAskForThePassword(string encryption, bool acceptsAnyCertificate, bool saved)
    {
        // Arrange
        var resource = new McpResource { Source = FtpResourceConstants.Type };
        resource.Put(new FtpConnectionMetadata { Host = "ftp.example.com", Username = "deploy", EncryptionMode = "Explicit", Password = Protect(FtpResourceConstants.DataProtectionPurpose, "secret") });
        var context = CreateContext(new FtpConnectionFieldsViewModel { Host = "ftp.example.com", Username = "deploy", EncryptionMode = encryption, ValidateAnyCertificate = acceptsAnyCertificate, Password = new SecretInputViewModel() });

        // Act
        await CreateFtpDriver().UpdateAsync(resource, context);

        // Assert
        Assert.Equal(saved ? [] : [nameof(FtpConnectionFieldsViewModel.Password)], ErrorKeys(context));
        Assert.Equal("Explicit", resource.GetOrCreate<FtpConnectionMetadata>().EncryptionMode);
        Assert.False(resource.GetOrCreate<FtpConnectionMetadata>().ValidateAnyCertificate);
    }

    [Fact]
    public async Task SftpResourceDriver_WhenAnotherHostKeyIsAccepted_ShouldAskForThePassword()
    {
        // Arrange
        var resource = new McpResource { Source = SftpResourceConstants.Type };
        resource.Put(new SftpConnectionMetadata { Host = "sftp.example.com", HostKeyFingerprint = Fingerprint, Username = "deploy", Password = Protect(SftpResourceConstants.DataProtectionPurpose, "secret") });
        var context = CreateContext(new SftpConnectionFieldsViewModel { Host = "sftp.example.com", HostKeyFingerprint = "SHA256:n4bQgYhMfWWaL+qgxVrQFaO/TxsrC4Is0V1sFbDwCgg", Username = "deploy", Password = new SecretInputViewModel() });

        // Act
        await new SftpResourceDisplayDriver(SecretServices.Create(_dataProtectionProvider), new PassThroughLocalizer<SftpResourceDisplayDriver>()).UpdateAsync(resource, context);

        // Assert
        Assert.Equal([nameof(SftpConnectionFieldsViewModel.Password)], ErrorKeys(context));
        Assert.Equal(Fingerprint, resource.GetOrCreate<SftpConnectionMetadata>().HostKeyFingerprint);
    }

    [Fact]
    public async Task FtpResourceDriver_WhenTheServerChangesWithANewPassword_ShouldStoreIt()
    {
        // Arrange
        var resource = new McpResource { Source = FtpResourceConstants.Type };
        resource.Put(new FtpConnectionMetadata { Host = "ftp.example.com", Password = Protect(FtpResourceConstants.DataProtectionPurpose, "secret") });
        var context = CreateContext(new FtpConnectionFieldsViewModel { Host = "new.example.com", Password = new SecretInputViewModel { Value = "new-secret" } });

        // Act
        await CreateFtpDriver().UpdateAsync(resource, context);

        // Assert
        Assert.True(context.Updater.ModelState.IsValid);
        var connection = resource.GetOrCreate<FtpConnectionMetadata>();
        Assert.Equal("new.example.com", connection.Host);
        Assert.Equal("new-secret", _dataProtectionProvider.CreateProtector(FtpResourceConstants.DataProtectionPurpose).Unprotect(connection.Password));
    }

    [Fact]
    public async Task FtpResourceDriver_WhenTheServerChangesAndThePasswordIsRemoved_ShouldStoreNone()
    {
        // Arrange
        var resource = new McpResource { Source = FtpResourceConstants.Type };
        resource.Put(new FtpConnectionMetadata { Host = "ftp.example.com", Password = Protect(FtpResourceConstants.DataProtectionPurpose, "secret") });
        var context = CreateContext(new FtpConnectionFieldsViewModel { Host = "new.example.com", Password = new SecretInputViewModel(), RemovePassword = true });

        // Act
        await CreateFtpDriver().UpdateAsync(resource, context);

        // Assert
        Assert.True(context.Updater.ModelState.IsValid);
        Assert.Equal("new.example.com", resource.GetOrCreate<FtpConnectionMetadata>().Host);
        Assert.Null(resource.GetOrCreate<FtpConnectionMetadata>().Password);
    }

    // The form posts the secret the record uses again. For another server that is choosing it anew, which takes a permission.
    [Theory]
    [InlineData("ftp.example.com", false, true)]
    [InlineData("new.example.com", true, true)]
    [InlineData("new.example.com", false, false)]
    public async Task FtpResourceDriver_WhenTheServerChanges_ShouldOnlyLetWhoMayViewSecretsKeepTheSecret(string host, bool canViewSecrets, bool saved)
    {
        // Arrange
        var secrets = new InMemorySecretManager();
        await secrets.SaveSecretAsync("Ftp.Password", new TextSecret { Text = "s3cret" });
        var resource = new McpResource { Source = FtpResourceConstants.Type };
        resource.Put(new FtpConnectionMetadata { Host = "ftp.example.com" });
        resource.SetSecretName(nameof(FtpConnectionMetadata.Password), "Ftp.Password");
        var driver = new FtpResourceDisplayDriver(SecretServices.Create(_dataProtectionProvider, secrets, canViewSecrets), new PassThroughLocalizer<FtpResourceDisplayDriver>(), _permissiveHost);
        var context = CreateContext(new FtpConnectionFieldsViewModel { Host = host, Password = new SecretInputViewModel { Source = SecretInputSource.Secret, SecretName = "Ftp.Password" } });

        // Act
        await driver.UpdateAsync(resource, context);

        // Assert
        Assert.Equal(saved, context.Updater.ModelState.IsValid);
        Assert.Equal(saved ? host : "ftp.example.com", resource.GetOrCreate<FtpConnectionMetadata>().Host);
        Assert.Equal("Ftp.Password", resource.GetStoredSecret(nameof(FtpConnectionMetadata.Password), null).SecretName);
        Assert.Equal(saved ? 0 : 1, context.Updater.ModelState.ErrorCount);
    }

    [Theory]
    // Nothing moved: everything stays.
    [InlineData("sftp.example.com", 22, "proxy.example.com", null, null, "")]
    // A missing host has its own error only.
    [InlineData(null, null, "proxy.example.com", null, null, "Host")]
    // Another server: the login is asked for, the password of the same proxy is kept.
    [InlineData("evil.example.com", null, "proxy.example.com", null, null, "Password")]
    [InlineData("sftp.example.com", 2222, "proxy.example.com", null, null, "Password")]
    // A new private key needs its passphrase again; a password does not.
    [InlineData("new.example.com", null, "proxy.example.com", null, "new-key", "Passphrase")]
    [InlineData("new.example.com", null, "proxy.example.com", "new-password", null, "")]
    // Another proxy can lead to another server.
    [InlineData("sftp.example.com", null, "evil.example.com", null, null, "Password,ProxyPassword")]
    [InlineData("sftp.example.com", null, "evil.example.com", "new-password", null, "ProxyPassword")]
    // Without a proxy the login goes straight to its server, and the password of the proxy has no use.
    [InlineData("sftp.example.com", null, null, null, null, "")]
    public async Task SftpDrivers_WhenTheServerOrTheProxyChanges_ShouldAskForItsCredentials(string host, int? port, string proxyHost, string password, string privateKey, string expected)
    {
        // Arrange
        var connection = new SftpConnectionMetadata
        {
            Host = "sftp.example.com",
            HostKeyFingerprint = Fingerprint,
            Username = "deploy",
            Password = Protect(SftpResourceConstants.DataProtectionPurpose, "stored-password"),
            PrivateKey = Protect(SftpResourceConstants.DataProtectionPurpose, "stored-key"),
            Passphrase = Protect(SftpResourceConstants.DataProtectionPurpose, "stored-passphrase"),
            ProxyType = "Socks5",
            ProxyHost = "proxy.example.com",
            ProxyPassword = Protect(SftpResourceConstants.DataProtectionPurpose, "stored-proxy"),
        };
        var resource = new McpResource { Source = SftpResourceConstants.Type };
        var fileSource = new FileSource { Source = SftpIngestionConnector.ConnectorName };
        resource.Put(connection);
        fileSource.Put(connection);

        var resourceContext = CreateContext(Fill(new SftpConnectionFieldsViewModel()));
        var fileSourceContext = CreateContext(Fill(new SftpFileSourceViewModel()));

        // Act
        await new SftpResourceDisplayDriver(SecretServices.Create(_dataProtectionProvider), new PassThroughLocalizer<SftpResourceDisplayDriver>()).UpdateAsync(resource, resourceContext);
        await new SftpFileSourceDisplayDriver(SecretServices.Create(_dataProtectionProvider), new PassThroughLocalizer<SftpFileSourceDisplayDriver>()).UpdateAsync(fileSource, fileSourceContext);

        // Assert
        var expectedKeys = expected.Split(',', StringSplitOptions.RemoveEmptyEntries);
        Assert.Equal(expectedKeys, ErrorKeys(resourceContext));
        Assert.Equal(expectedKeys, ErrorKeys(fileSourceContext));

        foreach (var saved in new[] { resource.GetOrCreate<SftpConnectionMetadata>(), fileSource.GetOrCreate<SftpConnectionMetadata>() })
        {
            // A stored credential is only ever next to the server it was entered for.
            var sameServer = saved.Host == "sftp.example.com" && (saved.Port is null or 22) && (saved.ProxyHost is null or "proxy.example.com");
            Assert.Equal(sameServer, saved.Passphrase == connection.Passphrase);
            Assert.Equal(sameServer, saved.PrivateKey == connection.PrivateKey);
            Assert.Equal(saved.ProxyHost == "proxy.example.com", saved.ProxyPassword == connection.ProxyPassword);
            Assert.Equal(expectedKeys.Length > 0 ? "sftp.example.com" : host, saved.Host);
        }

        TModel Fill<TModel>(TModel model)
            where TModel : SftpConnectionFieldsViewModel
        {
            model.Host = host;
            model.Port = port;
            model.HostKeyFingerprint = Fingerprint;
            model.Username = "deploy";
            model.Password = new SecretInputViewModel { Value = password };
            model.PrivateKey = privateKey;
            model.Passphrase = new SecretInputViewModel();
            model.ProxyType = proxyHost is null ? null : "Socks5";
            model.ProxyHost = proxyHost;
            model.ProxyPassword = new SecretInputViewModel();

            return model;
        }
    }

    private FtpResourceDisplayDriver CreateFtpDriver()
        => new(SecretServices.Create(_dataProtectionProvider), new PassThroughLocalizer<FtpResourceDisplayDriver>(), _permissiveHost);

    private string Protect(string purpose, string value)
        => _dataProtectionProvider.CreateProtector(purpose).Protect(value);

    private static string[] ErrorKeys(UpdateEditorContext context)
        => context.Updater.ModelState.Where(entry => entry.Value.Errors.Count > 0).Select(entry => entry.Key).Order().ToArray();

    private static UpdateEditorContext CreateContext(object submitted)
        => new(null, string.Empty, false, string.Empty, null, null, new FakeUpdateModel(submitted));

    private sealed class PassThroughLocalizer<T> : IStringLocalizer<T>
    {
        public LocalizedString this[string name] => new(name, name);

        public LocalizedString this[string name, params object[] arguments] => new(name, string.Format(name, arguments));

        public IEnumerable<LocalizedString> GetAllStrings(bool includeParentCultures) => [];
    }
}
