using System.Text.Json.Nodes;
using CrestApps.Core;
using CrestApps.Core.AI.Ftp;
using CrestApps.Core.AI.Ftp.Models;
using CrestApps.Core.AI.Mcp.Models;
using CrestApps.Core.AI.Sftp;
using CrestApps.Core.AI.Sftp.Models;
using CrestApps.OrchardCore.AI.Core.Recipes;
using CrestApps.OrchardCore.AI.FileTransfer.Core;
using CrestApps.OrchardCore.AI.FileTransfer.Core.ViewModels;
using CrestApps.OrchardCore.AI.Mcp.Resources.Ftp.Drivers;
using CrestApps.OrchardCore.AI.Mcp.Resources.Sftp.Drivers;
using CrestApps.OrchardCore.Core.Security;
using CrestApps.OrchardCore.Tests.Doubles;
using CrestApps.OrchardCore.Tests.Telephony.Doubles;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Options;
using OrchardCore.Secrets;

namespace CrestApps.OrchardCore.Tests.Modules.AI.FileTransfer;

/// <summary>
/// A stored FTP or SFTP credential is sent only the way it was entered for. A new host key or proxy, or a less protected
/// connection, would let someone else receive it although the address stays, so the editors ask for it again, and recipes
/// and the API do not keep it.
/// </summary>
public sealed class FileTransferDestinationTests
{
    private const string Key = "SHA256:47DEQpj8HBSa+/TImW+5JCeuQeRkm5NMpJWZG3hSuFU";
    private const string OtherKey = "SHA256:n4bQgYhMfWWaL+qgxVrQFaO/TxsrC4Is0V1sFbDwCgg";

    private readonly EphemeralDataProtectionProvider _protection = new();

    [Theory]
    [InlineData(Key, Key, true)]
    [InlineData(Key, Key + "=", true)]
    [InlineData(Key, "47DEQpj8HBSa+/TImW+5JCeuQeRkm5NMpJWZG3hSuFU", true)]
    [InlineData(Key + ", " + OtherKey, OtherKey, true)]
    [InlineData(Key, null, true)]
    [InlineData(Key, OtherKey, false)]
    [InlineData(Key, Key + "\n" + OtherKey, false)]
    [InlineData(null, Key, false)]
    [InlineData(" ", Key, false)]
    public void IsSameHostKey_IsTrue_UnlessAKeyIsAdded(string current, string next, bool expected)
        => Assert.Equal(expected, FileTransferDestination.IsSameHostKey(current, next));

    [Theory]
    [InlineData(null, null, null, null, null, null, true)]
    [InlineData("Http", "proxy.example.com", 8080, "http", " PROXY.example.com ", 8080, true)]
    [InlineData("Http", "proxy.example.com", 8080, null, null, null, true)]
    [InlineData("Http", "proxy.example.com", 8080, "None", "evil.example.net", 8080, true)]
    [InlineData(null, "proxy.example.com", 8080, "Http", "proxy.example.com", 8080, false)]
    [InlineData("None", null, null, "Socks5", "evil.example.net", 1080, false)]
    [InlineData("Http", "proxy.example.com", 8080, "Http", "evil.example.net", 8080, false)]
    [InlineData("Http", "proxy.example.com", 8080, "Http", "proxy.example.com", 3128, false)]
    [InlineData("Http", "proxy.example.com", 8080, "Socks5", "proxy.example.com", 8080, false)]
    public void IsSameProxy_IsTrue_UnlessAProxyIsAddedOrChanged(string currentType, string currentHost, int? currentPort, string nextType, string nextHost, int? nextPort, bool expected)
        => Assert.Equal(expected, FileTransferDestination.IsSameProxy(currentType, currentHost, currentPort, nextType, nextHost, nextPort));

    [Theory]
    [InlineData("Explicit", false, "None", false, true)]
    [InlineData("Explicit", false, null, false, true)]
    [InlineData("Implicit", false, "Auto", false, true)]
    [InlineData("Auto", false, "None", false, true)]
    [InlineData("Explicit", false, "Explicit", true, true)]
    [InlineData("Auto", false, "Explicit", true, true)]
    [InlineData("Explicit", false, "implicit", false, false)]
    [InlineData("Explicit", true, "Explicit", true, false)]
    [InlineData("Explicit", true, "Explicit", false, false)]
    [InlineData("Auto", false, "Explicit", false, false)]
    [InlineData("None", false, "Explicit", true, false)]
    [InlineData(null, false, "None", true, false)]
    public void IsLessProtected_IsTrue_OnlyWhenThePasswordIsLessProtected(string currentMode, bool currentAny, string nextMode, bool nextAny, bool expected)
        => Assert.Equal(expected, FileTransferDestination.IsLessProtected(currentMode, currentAny, nextMode, nextAny));

    /// <summary>
    /// Verifies that the SFTP editor asks for the password, the private key and its passphrase again when the server is
    /// accepted with another key or reached through another proxy, and keeps them otherwise.
    /// </summary>
    [Theory]
    [InlineData(Key, "Http", "proxy.example.com", true)]
    [InlineData(Key, null, null, true)]
    [InlineData(OtherKey, "Http", "proxy.example.com", false)]
    [InlineData(Key + "," + OtherKey, "Http", "proxy.example.com", false)]
    [InlineData(Key, "Http", "evil.example.net", false)]
    [InlineData(Key, "Socks5", "proxy.example.com", false)]
    public async Task TheSftpEditor_AsksForTheCredentialsAgain_WhenTheHostKeyOrTheProxyChanges(string fingerprint, string proxyType, string proxyHost, bool saves)
    {
        // Arrange
        var resource = new McpResource { Source = SftpResourceConstants.Type };
        resource.Put(new SftpConnectionMetadata
        {
            Host = "sftp.example.com",
            HostKeyFingerprint = Key,
            Username = "deploy",
            Password = "stored-password",
            PrivateKey = "stored-key",
            Passphrase = "stored-passphrase",
            ProxyType = "Http",
            ProxyHost = "proxy.example.com",
        });
        var driver = new SftpResourceDisplayDriver(SecretServices.Create(_protection), new PassThroughStringLocalizer<SftpResourceDisplayDriver>());
        var context = PostedFormUpdateModel.CreateContext(new SftpConnectionFieldsViewModel
        {
            Host = "sftp.example.com",
            HostKeyFingerprint = fingerprint,
            Username = "deploy",
            ProxyType = proxyType,
            ProxyHost = proxyHost,
        });

        // Act
        await driver.UpdateAsync(resource, context);

        // Assert
        var connection = resource.GetOrCreate<SftpConnectionMetadata>();
        Assert.Equal(saves, context.Updater.ModelState.IsValid);
        Assert.Equal("stored-password", connection.Password);
        Assert.Equal("stored-key", connection.PrivateKey);
        Assert.Equal("stored-passphrase", connection.Passphrase);

        // A refused change leaves the stored connection as it was, so the credentials stay beside their own server.
        Assert.Equal(Key, connection.HostKeyFingerprint);
        Assert.Equal(saves ? proxyHost : "proxy.example.com", connection.ProxyHost);
        Assert.Equal(saves ? proxyType : "Http", connection.ProxyType);
    }

    [Fact]
    public async Task TheSftpEditor_SavesANewHostKey_WithTheCredentialEnteredAgain()
    {
        // Arrange
        var resource = new McpResource { Source = SftpResourceConstants.Type };
        resource.Put(new SftpConnectionMetadata { Host = "sftp.example.com", HostKeyFingerprint = Key, Username = "deploy", Password = "stored-password" });
        var driver = new SftpResourceDisplayDriver(SecretServices.Create(_protection), new PassThroughStringLocalizer<SftpResourceDisplayDriver>());
        var context = PostedFormUpdateModel.CreateContext(new SftpConnectionFieldsViewModel
        {
            Host = "sftp.example.com",
            HostKeyFingerprint = OtherKey,
            Username = "deploy",
            Password = new SecretInputViewModel { Value = "entered" },
        });

        // Act
        await driver.UpdateAsync(resource, context);

        // Assert
        Assert.True(context.Updater.ModelState.IsValid);
        Assert.Equal("entered", _protection.CreateProtector(SftpResourceConstants.DataProtectionPurpose).Unprotect(resource.GetOrCreate<SftpConnectionMetadata>().Password));
    }

    /// <summary>
    /// Verifies that the FTP editor asks for the password again only when the connection gets less protected, and not on an
    /// anonymous connection, which sends none.
    /// </summary>
    [Theory]
    [InlineData("Explicit", false, "deploy", true, "stored")]
    [InlineData("Implicit", false, "deploy", true, "stored")]
    [InlineData("None", false, "deploy", false, "stored")]
    [InlineData("Auto", false, "deploy", false, "stored")]
    [InlineData("Explicit", true, "deploy", false, "stored")]
    [InlineData("None", false, null, true, null)]
    public async Task TheFtpEditor_AsksForThePasswordAgain_WhenTheConnectionIsLessProtected(string mode, bool anyCertificate, string username, bool saves, string password)
    {
        // Arrange
        var resource = new McpResource { Source = FtpResourceConstants.Type };
        resource.Put(new FtpConnectionMetadata { Host = "ftp.example.com", Username = "deploy", Password = "stored", EncryptionMode = "Explicit" });
        var driver = new FtpResourceDisplayDriver(SecretServices.Create(_protection), new PassThroughStringLocalizer<FtpResourceDisplayDriver>(), Options.Create(new FileTransferHostOptions()));
        var context = PostedFormUpdateModel.CreateContext(new FtpConnectionFieldsViewModel { Host = "ftp.example.com", Username = username, EncryptionMode = mode, ValidateAnyCertificate = anyCertificate });

        // Act
        await driver.UpdateAsync(resource, context);

        // Assert
        Assert.Equal(saves, context.Updater.ModelState.IsValid);
        Assert.Equal(!saves, context.Updater.ModelState.TryGetValue(nameof(FtpConnectionFieldsViewModel.Password), out var entry) && entry.Errors.Count > 0);
        var connection = resource.GetOrCreate<FtpConnectionMetadata>();
        Assert.Equal(password, connection.Password);

        // A refused change leaves the stored connection as it was, as protected as the password was entered for.
        Assert.Equal(saves ? mode : "Explicit", connection.EncryptionMode);
        Assert.False(connection.ValidateAnyCertificate);
    }

    [Fact]
    public async Task TheFtpEditor_KeepsThePassword_WhenTheConnectionIsBetterProtected()
    {
        // Arrange
        var resource = new McpResource { Source = FtpResourceConstants.Type };
        resource.Put(new FtpConnectionMetadata { Host = "ftp.example.com", Username = "deploy", Password = "stored", EncryptionMode = "Auto", ValidateAnyCertificate = true });
        var driver = new FtpResourceDisplayDriver(SecretServices.Create(_protection), new PassThroughStringLocalizer<FtpResourceDisplayDriver>(), Options.Create(new FileTransferHostOptions()));
        var context = PostedFormUpdateModel.CreateContext(new FtpConnectionFieldsViewModel { Host = "ftp.example.com", Username = "deploy", EncryptionMode = "Explicit" });

        // Act
        await driver.UpdateAsync(resource, context);

        // Assert
        Assert.True(context.Updater.ModelState.IsValid);
        Assert.Equal("stored", resource.GetOrCreate<FtpConnectionMetadata>().Password);
    }

    /// <summary>
    /// Verifies the same rules for a recipe or an API call, which change the connection as JSON.
    /// </summary>
    [Theory]
    [InlineData("SftpConnectionMetadata", """{ "HostKeyFingerprint": "SHA256:other" }""", "Password,PrivateKey,Passphrase")]
    [InlineData("SftpConnectionMetadata", """{ "ProxyHost": "evil.example.net" }""", "Password,PrivateKey,Passphrase,ProxyPassword")]
    [InlineData("SftpConnectionMetadata", """{ "ProxyPort": 3128 }""", "Password,PrivateKey,Passphrase,ProxyPassword")]
    [InlineData("SftpConnectionMetadata", """{ "ProxyType": "Socks5" }""", "Password,PrivateKey,Passphrase")]
    [InlineData("SftpConnectionMetadata", """{ "ProxyType": null }""", "")]
    [InlineData("SftpConnectionMetadata", """{ "Username": "other" }""", "")]
    [InlineData("FtpConnectionMetadata", """{ "EncryptionMode": "None" }""", "Password")]
    [InlineData("FtpConnectionMetadata", """{ "EncryptionMode": null }""", "Password")]
    [InlineData("FtpConnectionMetadata", """{ "ValidateAnyCertificate": true }""", "Password")]
    [InlineData("FtpConnectionMetadata", """{ "ValidateAnyCertificate": "true" }""", "Password")]
    [InlineData("FtpConnectionMetadata", """{ "EncryptionMode": "Implicit" }""", "")]
    public void ARecipeOrApiChange_DoesNotKeepTheStoredCredentials(string name, string changes, string cleared)
    {
        // Arrange
        var connection = name == "FtpConnectionMetadata"
            ? """{ "Host": "files.example.com", "Password": "stored", "EncryptionMode": "Explicit", "ValidateAnyCertificate": false }"""
            : """{ "Host": "files.example.com", "HostKeyFingerprint": "SHA256:first", "Password": "stored", "PrivateKey": "stored", "Passphrase": "stored", "ProxyType": "Http", "ProxyHost": "proxy.example.com", "ProxyPort": 8080, "ProxyPassword": "stored" }""";
        var stored = new JsonObject { [name] = JsonNode.Parse(connection) };
        var changed = stored.DeepClone().AsObject();

        foreach (var (member, value) in JsonNode.Parse(changes).AsObject())
        {
            changed[name][member] = value?.DeepClone();
        }

        // Act
        var moved = IngestionSourceCredentials.ClearMovedSecrets(stored, changed);

        // Assert
        var expected = cleared.Split(',', StringSplitOptions.RemoveEmptyEntries);
        Assert.Equal(expected.Select(secret => $"{name}.{secret}").Order(StringComparer.Ordinal), moved.Order(StringComparer.Ordinal));
        Assert.All(expected, secret => Assert.Null(changed[name][secret]));
    }
}
