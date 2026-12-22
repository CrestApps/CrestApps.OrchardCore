using System.Net;
using System.Security.Claims;
using System.Text;
using CrestApps.OrchardCore.Core.Security;
using CrestApps.OrchardCore.Shipping.Drivers;
using CrestApps.OrchardCore.Shipping.Models;
using CrestApps.OrchardCore.Shipping.Services;
using CrestApps.OrchardCore.Shipping.ViewModels;
using CrestApps.OrchardCore.Tests.Doubles;
using CrestApps.OrchardCore.Tests.SigningKeys;
using CrestApps.OrchardCore.Tests.Telephony.Doubles;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Localization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using OrchardCore.DisplayManagement.Notify;
using OrchardCore.Secrets;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.Tests.Shipping;

/// <summary>
/// Saving the EasyPost settings registers a webhook at EasyPost, whose id and signing secret are saved with them. When the
/// save is refused, nothing may change at EasyPost.
/// </summary>
public sealed class EasyPostSettingsDisplayDriverTests
{
    private readonly EphemeralDataProtectionProvider _protection = new();
    private readonly List<string> _calls = [];

    [Theory]
    [InlineData(false, 0)]
    [InlineData(true, 1)]
    public async Task ChoosingASecret_RegistersTheWebhookOnlyWhenTheSaveIsAccepted(bool canViewSecrets, int expectedCalls)
    {
        // Arrange
        var secrets = new InMemorySecretManager();
        await secrets.SaveSecretAsync("EasyPost.ApiKey", new TextSecret { Text = "EZTK_secret" });

        var services = SecretServices.Create(_protection, secrets, canViewSecrets);
        var settings = new EasyPostSettings { IsEnabled = true, ApiKey = _protection.ProtectSetting(EasyPostCarrierProvider.ProtectionPurpose, "EZTK_stored") };
        var context = PostedFormUpdateModel.CreateContext(new EasyPostSettingsViewModel
        {
            IsEnabled = true,
            ApiKey = new SecretInputViewModel { Source = SecretInputSource.Secret, SecretName = "EasyPost.ApiKey" },
        });

        // Act
        await CreateDriver(services).UpdateAsync(new SiteSettings { BaseUrl = "https://shop.example.com" }, settings, context);

        // Assert
        Assert.Equal(canViewSecrets, context.Updater.ModelState.IsValid);
        Assert.Equal(expectedCalls, _calls.Count);
        Assert.Equal(canViewSecrets ? "hook_1" : null, settings.WebhookId);
    }

    private EasyPostSettingsDisplayDriver CreateDriver(IServiceProvider services)
    {
        var factory = new Mock<IHttpClientFactory>();
        factory
            .Setup(value => value.CreateClient(EasyPostCarrierProvider.HttpClientName))
            .Returns(() => new HttpClient(new RecordingHandler(_calls)) { BaseAddress = new Uri("https://api.easypost.test/v2/") });

        var authorization = new Mock<IAuthorizationService>();
        authorization
            .Setup(service => service.AuthorizeAsync(It.IsAny<ClaimsPrincipal>(), It.IsAny<object>(), It.IsAny<IEnumerable<IAuthorizationRequirement>>()))
            .ReturnsAsync(AuthorizationResult.Success());

        return new EasyPostSettingsDisplayDriver(
            new EasyPostCarrierProvider(factory.Object, Mock.Of<ISiteService>(), services, NullLogger<EasyPostCarrierProvider>.Instance, new PassThroughStringLocalizer<EasyPostCarrierProvider>()),
            services.GetRequiredService<IHttpContextAccessor>(),
            authorization.Object,
            _protection,
            services,
            Mock.Of<INotifier>(),
            new PassThroughStringLocalizer<EasyPostSettingsDisplayDriver>(),
            Mock.Of<IHtmlLocalizer<EasyPostSettingsDisplayDriver>>());
    }

    private sealed class RecordingHandler : HttpMessageHandler
    {
        private readonly List<string> _calls;

        public RecordingHandler(List<string> calls)
        {
            _calls = calls;
        }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            _calls.Add($"{request.Method} {request.RequestUri}");

            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.Created) { Content = new StringContent("""{"id":"hook_1"}""", Encoding.UTF8, "application/json") });
        }
    }
}
