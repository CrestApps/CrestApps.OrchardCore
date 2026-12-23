using System.Security.Claims;
using CrestApps.OrchardCore.Fundraising.Drivers;
using CrestApps.OrchardCore.Fundraising.Models;
using CrestApps.OrchardCore.Fundraising.ViewModels;
using CrestApps.OrchardCore.Tests.Doubles;
using CrestApps.OrchardCore.Tests.Telephony.Doubles;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Moq;
using OrchardCore.Entities;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.Tests.Fundraising;

/// <summary>
/// The receipt statement: a site that never saved its settings has the default one, and a site that cleared it has none
/// once the settings are saved and read back.
/// </summary>
public sealed class FundraisingSettingsDisplayDriverTests
{
    [Theory]
    [InlineData(null, "")]
    [InlineData("   ", "")]
    [InlineData("  Thank you for your gift.  ", "Thank you for your gift.")]
    public async Task TheReceiptStatement_IsReadBackAsItWasSaved(string posted, string expected)
    {
        // Arrange
        var site = new Entity();
        var settings = site.GetOrCreate<FundraisingSettings>();
        var context = PostedFormUpdateModel.CreateContext(new FundraisingSettingsViewModel { ReceiptStatement = posted });

        // Act
        await CreateDriver().UpdateAsync(Mock.Of<ISite>(), settings, context);
        site.Put(settings);

        // Assert
        Assert.Equal(expected, site.GetOrCreate<FundraisingSettings>().ReceiptStatement);
    }

    [Fact]
    public void TheReceiptStatement_OfASiteThatSavedNone_IsTheDefault()
        => Assert.Equal("No goods or services were provided in exchange for this contribution.", new Entity().GetOrCreate<FundraisingSettings>().ReceiptStatement);

    private static FundraisingSettingsDisplayDriver CreateDriver()
    {
        var authorizationService = new Mock<IAuthorizationService>();
        authorizationService
            .Setup(service => service.AuthorizeAsync(It.IsAny<ClaimsPrincipal>(), It.IsAny<object>(), It.IsAny<IEnumerable<IAuthorizationRequirement>>()))
            .ReturnsAsync(AuthorizationResult.Success());

        return new FundraisingSettingsDisplayDriver(
            new HttpContextAccessor { HttpContext = new DefaultHttpContext { User = new ClaimsPrincipal(new ClaimsIdentity("Test")) } },
            authorizationService.Object,
            new PassThroughStringLocalizer<FundraisingSettingsDisplayDriver>());
    }
}
