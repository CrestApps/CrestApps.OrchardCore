using System.Security.Claims;
using CrestApps.OrchardCore.Payments.Models;
using CrestApps.OrchardCore.Products.Core.Services;
using CrestApps.OrchardCore.Subscriptions.Core.Models;
using CrestApps.OrchardCore.Subscriptions.Drivers;
using CrestApps.OrchardCore.Subscriptions.ViewModels;
using CrestApps.OrchardCore.Tests.Doubles;
using CrestApps.OrchardCore.Tests.Telephony.Doubles;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Moq;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.Tests.Subscriptions;

/// <summary>
/// How many days a subscriber keeps access without paying, on the Subscriptions settings page.
/// </summary>
public sealed class SubscriptionSettingsDisplayDriverTests
{
    [Theory]
    [InlineData(0, 0)]
    [InlineData(14, 14)]
    [InlineData(SubscriptionSettings.MaxDunningGraceDays, SubscriptionSettings.MaxDunningGraceDays)]
    [InlineData(null, null)]
    [InlineData(-1, null)]
    [InlineData(SubscriptionSettings.MaxDunningGraceDays + 1, null)]
    public async Task UpdateAsync_SavesTheGraceDays_WithinTheirLimits(int? entered, int? saved)
    {
        // Arrange
        var settings = new SubscriptionSettings();
        var context = PostedFormUpdateModel.CreateContext(new SubscriptionSettingsViewModel { Currency = "USD", DunningGraceDays = entered });

        // Act
        await CreateDriver().UpdateAsync(Mock.Of<ISite>(), settings, context);

        // Assert
        Assert.Equal(saved.HasValue, context.Updater.ModelState.IsValid);
        Assert.Equal(saved ?? 7, settings.DunningGraceDays);
    }

    private static SubscriptionSettingsDisplayDriver CreateDriver()
    {
        var currencies = new Mock<IProductCurrencyProvider>();
        currencies.Setup(provider => provider.FindByCodeAsync("USD", It.IsAny<CancellationToken>())).ReturnsAsync(new CurrencyDefinition { CurrencyCode = "USD" });
        currencies.Setup(provider => provider.GetCurrenciesAsync(It.IsAny<CancellationToken>())).ReturnsAsync([]);

        var authorizationService = new Mock<IAuthorizationService>();
        authorizationService
            .Setup(service => service.AuthorizeAsync(It.IsAny<ClaimsPrincipal>(), It.IsAny<object>(), It.IsAny<IEnumerable<IAuthorizationRequirement>>()))
            .ReturnsAsync(AuthorizationResult.Success());

        return new SubscriptionSettingsDisplayDriver(
            new HttpContextAccessor { HttpContext = new DefaultHttpContext() },
            authorizationService.Object,
            currencies.Object,
            new PassThroughStringLocalizer<SubscriptionSettingsDisplayDriver>());
    }
}
