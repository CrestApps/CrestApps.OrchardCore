using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using CrestApps.OrchardCore.AccountingSync;
using CrestApps.OrchardCore.AccountingSync.Core.Services;
using CrestApps.OrchardCore.AccountingSync.Drivers;
using CrestApps.OrchardCore.AccountingSync.Endpoints;
using CrestApps.OrchardCore.AccountingSync.Models;
using CrestApps.OrchardCore.AccountingSync.Services;
using CrestApps.OrchardCore.AccountingSync.ViewModels;
using CrestApps.OrchardCore.DataConnectors;
using CrestApps.OrchardCore.Tests.Doubles;
using CrestApps.OrchardCore.Tests.SigningKeys;
using CrestApps.OrchardCore.Webhooks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using OrchardCore.Entities;
using OrchardCore.Environment.Shell;
using OrchardCore.Secrets;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.Tests.AccountingSync;

/// <summary>
/// The key the accounting package signs its webhooks with, from the settings page to the check of a webhook: typed, it is
/// stored protected; chosen as a secret, only its name is stored; without one, every webhook is refused.
/// </summary>
public sealed class AccountingWebhookKeyTests
{
    private const string Key = "webhook-key-31c7";
    private const string SecretName = "Accounting.WebhookKey";

    private readonly EphemeralDataProtectionProvider _protection = new();
    private readonly InMemorySecretManager _secrets = new();
    private readonly AccountingSyncSettings _settings = new() { ProviderName = FakeAccountingProvider.TechnicalName };

    [Fact]
    public async Task ATypedKey_IsStoredProtected_AndChecksTheWebhooks()
    {
        // Act
        var modelState = await SaveAsync(new SecretInputViewModel { Value = $" {Key} " });

        // Assert
        Assert.True(modelState.IsValid);
        Assert.NotEmpty(_settings.WebhookKey);
        Assert.DoesNotContain(Key, _settings.WebhookKey, StringComparison.Ordinal);
        Assert.True(string.IsNullOrEmpty(_settings.WebhookKeySecretName));
        Assert.Equal(StatusCodes.Status200OK, await PostWebhookAsync(Key));
        Assert.Equal(StatusCodes.Status401Unauthorized, await PostWebhookAsync("another-key"));
    }

    [Fact]
    public async Task AChosenSecret_IsStoredByItsName_AndChecksTheWebhooks()
    {
        // Arrange
        await _secrets.SaveSecretAsync(SecretName, new TextSecret { Text = Key });

        // Act
        var modelState = await SaveAsync(new SecretInputViewModel { Source = SecretInputSource.Secret, SecretName = SecretName });

        // Assert
        Assert.True(modelState.IsValid);
        Assert.Equal(SecretName, _settings.WebhookKeySecretName);
        Assert.True(string.IsNullOrEmpty(_settings.WebhookKey));
        Assert.Equal(StatusCodes.Status200OK, await PostWebhookAsync(Key));

        // The secret is deleted: the webhooks are refused, not accepted without a check.
        await _secrets.RemoveSecretAsync(SecretName);
        Assert.Equal(StatusCodes.Status401Unauthorized, await PostWebhookAsync(Key));
    }

    [Fact]
    public async Task ABlankField_KeepsTheKey_AndTheCheckBoxRemovesIt()
    {
        // Arrange
        await SaveAsync(new SecretInputViewModel { Value = Key });
        var stored = _settings.WebhookKey;

        // Act and assert
        await SaveAsync(new SecretInputViewModel());
        Assert.Equal(stored, _settings.WebhookKey);

        await SaveAsync(new SecretInputViewModel(), remove: true);
        Assert.Null(_settings.WebhookKey);
        Assert.Equal(StatusCodes.Status401Unauthorized, await PostWebhookAsync(Key));
        Assert.Equal(StatusCodes.Status401Unauthorized, await PostWebhookAsync(string.Empty));
    }

    private async Task<ModelStateDictionary> SaveAsync(SecretInputViewModel posted, bool remove = false)
    {
        var services = SecretServices.Create(_protection, _secrets);
        var authorization = new Mock<IAuthorizationService>();

        authorization
            .Setup(service => service.AuthorizeAsync(It.IsAny<ClaimsPrincipal>(), It.IsAny<object>(), It.IsAny<IEnumerable<IAuthorizationRequirement>>()))
            .ReturnsAsync(AuthorizationResult.Success());

        var driver = new AccountingSyncSettingsDisplayDriver(
            services.GetRequiredService<IHttpContextAccessor>(),
            authorization.Object,
            _secrets,
            [new FakeAccountingProvider()],
            new FixedOffsetLocalClock(() => new DateTime(2026, 11, 16, 17, 0, 0, DateTimeKind.Utc), TimeSpan.FromHours(-5)),
            new PassThroughStringLocalizer<AccountingSyncSettingsDisplayDriver>(),
            connections: services.GetService<IDataConnectionResolver>());
        var context = PostedFormUpdateModel.CreateContext(new AccountingSyncSettingsViewModel
        {
            ProviderName = FakeAccountingProvider.TechnicalName,
            WebhookKey = posted,
            RemoveWebhookKey = remove,
        });

        await driver.UpdateAsync(new SiteSettings(), _settings, context);

        return context.Updater.ModelState;
    }

    // An empty body tells of no change, so a webhook with the right signature is answered and nothing is stored.
    private async Task<int> PostWebhookAsync(string key)
    {
        var site = new SiteSettings();
        site.Put(_settings);

        var services = new ServiceCollection()
            .AddLogging()
            .AddSingleton<IDataProtectionProvider>(_protection)
            .AddSingleton<ISecretManager>(_secrets)
            .AddSingleton<IAccountingProvider>(new FakeAccountingProvider())
            .AddSingleton<IWebhookSignatureValidator>(AccountingWebhookEndpoint.Sha256Base64)
            .AddSingleton(Mock.Of<IProviderWebhookInbox>())
            .BuildServiceProvider();

        var context = new DefaultHttpContext { RequestServices = services };
        context.Request.Method = HttpMethods.Post;
        context.Request.Headers["x-fake-signature"] = Convert.ToBase64String(HMACSHA256.HashData(Encoding.UTF8.GetBytes(key), Array.Empty<byte>()));

        var result = await AccountingWebhookEndpoint.HandleAsync(
            FakeAccountingProvider.TechnicalName,
            context,
            Mock.Of<ISiteService>(service => service.GetSiteSettingsAsync() == Task.FromResult<ISite>(site)),
            Mock.Of<IShellHost>(),
            new ShellSettings { Name = "Default" },
            NullLogger<AccountingWebhookInboxHandler>.Instance);

        return Assert.IsAssignableFrom<IStatusCodeHttpResult>(result).StatusCode ?? 0;
    }
}
