using CrestApps.Core.AI.Models;
using CrestApps.Core.AI.Sftp.Models;
using CrestApps.OrchardCore.AI.FileTransfer.Core.Drivers;
using CrestApps.OrchardCore.AI.FileTransfer.Core.ViewModels;
using CrestApps.OrchardCore.Core.Security;
using CrestApps.OrchardCore.Tests.Doubles;
using CrestApps.OrchardCore.Tests.SigningKeys;
using CrestApps.OrchardCore.Tests.Telephony.Doubles;
using Microsoft.AspNetCore.DataProtection;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.Secrets;

namespace CrestApps.OrchardCore.Tests.Modules.AI.Drivers;

/// <summary>
/// The passphrase of a key and the password of a proxy are optional on an SFTP connection, so they can be removed, also when
/// the secret that held them was deleted.
/// </summary>
public sealed class SftpConnectionDisplayDriverBaseTests
{
    private const string Fingerprint = "SHA256:47DEQpj8HBSa+/TImW+5JCeuQeRkm5NMpJWZG3hSuFU";

    private readonly EphemeralDataProtectionProvider _protection = new();

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ApplyConnectionFields_OptionalSecretsThatWereDeleted_CanBeRemoved(bool remove)
    {
        // Arrange: the list no longer holds the secrets, so it posts none.
        var source = new FileSource();
        source.SetSecretName(nameof(SftpConnectionMetadata.Passphrase), "Deleted.Passphrase");
        source.SetSecretName(nameof(SftpConnectionMetadata.ProxyPassword), "Deleted.ProxyPassword");

        var stored = new SftpConnectionMetadata { Host = "sftp.example.com", HostKeyFingerprint = Fingerprint, Password = "stored-password", ProxyHost = "proxy.example.com" };
        var context = PostedFormUpdateModel.CreateContext(null);
        var model = new SftpConnectionFieldsViewModel
        {
            Host = "sftp.example.com",
            HostKeyFingerprint = Fingerprint,
            Username = "user",
            ProxyHost = "proxy.example.com",
            Passphrase = new SecretInputViewModel { Source = SecretInputSource.Secret },
            RemovePassphrase = remove,
            ProxyPassword = new SecretInputViewModel { Source = SecretInputSource.Secret },
            RemoveProxyPassword = remove,
        };

        // Act
        var connection = await new TestDriver(SecretServices.Create(_protection, new InMemorySecretManager())).ApplyAsync(context, model, source, stored);

        // Assert
        Assert.Equal(remove, context.Updater.ModelState.IsValid);
        Assert.Equal(!remove, source.GetStoredSecret(nameof(SftpConnectionMetadata.Passphrase), null).IsSet);
        Assert.Equal(!remove, source.GetStoredSecret(nameof(SftpConnectionMetadata.ProxyPassword), null).IsSet);
        Assert.Equal("stored-password", connection.Password);
    }

    private sealed class TestDriver : SftpConnectionDisplayDriverBase<FileSource>
    {
        public TestDriver(IServiceProvider serviceProvider)
            : base(serviceProvider, new PassThroughStringLocalizer<TestDriver>())
        {
        }

        public Task<SftpConnectionMetadata> ApplyAsync(UpdateEditorContext context, SftpConnectionFieldsViewModel model, FileSource source, SftpConnectionMetadata existing)
            => ApplyConnectionFieldsAsync(context, model, source, existing);
    }
}
