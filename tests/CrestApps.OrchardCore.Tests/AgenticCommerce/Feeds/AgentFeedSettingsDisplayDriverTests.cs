using System.Security.Claims;
using CrestApps.OrchardCore.AgenticCommerce.Feeds;
using CrestApps.OrchardCore.Products.Core.Feeds;
using CrestApps.OrchardCore.Tests.Doubles;
using CrestApps.OrchardCore.Tests.SigningKeys;
using CrestApps.OrchardCore.Tests.Telephony.Doubles;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Moq;
using OrchardCore.Secrets;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.Tests.AgenticCommerce.Feeds;

/// <summary>
/// The passphrase of the SFTP key is optional, so it can be removed without removing the key, also when the secret that
/// held it was deleted.
/// </summary>
public sealed class AgentFeedSettingsDisplayDriverTests
{
    private readonly EphemeralDataProtectionProvider _protection = new();

    [Theory]
    [InlineData(false, false, false, true, true)]
    [InlineData(true, false, true, true, false)]
    [InlineData(false, true, true, false, false)]
    public async Task APassphraseWhoseSecretWasDeleted_CanBeRemovedWithoutTheKey(bool removePassphrase, bool removeKey, bool isValid, bool keepsKey, bool keepsPassphrase)
    {
        // Arrange: the list no longer holds the secret, so it posts none.
        var services = SecretServices.Create(_protection, new InMemorySecretManager());
        var settings = new AgentFeedSettings
        {
            Sftp = new AgentFeedSftpSettings { PrivateKey = "stored-key", PrivateKeyPassphraseSecretName = "Deleted.Passphrase" },
        };
        var context = PostedFormUpdateModel.CreateContext(new AgentFeedSettingsViewModel
        {
            SftpPrivateKeyPassphrase = new SecretInputViewModel { Source = SecretInputSource.Secret },
            RemoveSftpPrivateKeyPassphrase = removePassphrase,
            RemoveSftpPrivateKey = removeKey,
        });

        // Act
        await CreateDriver(services).UpdateAsync(new SiteSettings(), settings, context);

        // Assert
        Assert.Equal(isValid, context.Updater.ModelState.IsValid);
        Assert.Equal(keepsKey ? "stored-key" : null, settings.Sftp.PrivateKey);
        Assert.Equal(keepsPassphrase, settings.Sftp.StoredPrivateKeyPassphrase.IsSet);
    }

    private AgentFeedSettingsDisplayDriver CreateDriver(IServiceProvider services)
    {
        var authorization = new Mock<IAuthorizationService>();
        authorization
            .Setup(service => service.AuthorizeAsync(It.IsAny<ClaimsPrincipal>(), It.IsAny<object>(), It.IsAny<IEnumerable<IAuthorizationRequirement>>()))
            .ReturnsAsync(AuthorizationResult.Success());

        // The feed is read only when the page is shown.
        return new AgentFeedSettingsDisplayDriver(
            services.GetRequiredService<IHttpContextAccessor>(),
            authorization.Object,
            feeds: null,
            Mock.Of<IProductFeedService>(),
            new InMemoryDocumentManager<AgentFeedStatusDocument>(),
            _protection,
            services,
            Mock.Of<IHostEnvironment>(),
            new PassThroughStringLocalizer<AgentFeedSettingsDisplayDriver>());
    }
}
