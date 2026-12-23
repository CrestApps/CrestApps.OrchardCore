using System.Text.Json.Nodes;
using CrestApps.OrchardCore.Banking.BankDebits;
using CrestApps.OrchardCore.Banking.BankDebits.Models;
using CrestApps.OrchardCore.Banking.BankDebits.Recipes;
using CrestApps.OrchardCore.Tests.Doubles;
using Moq;
using OrchardCore.Entities;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.Tests.BankDebits;

/// <summary>
/// The most one debit takes protects payers, so an import never takes the limit away by mistake.
/// </summary>
public sealed class BankDebitSettingsRecipeStepTests
{
    [Theory]
    [InlineData("0", false, "500")]
    [InlineData("-1", false, "500")]
    [InlineData("250", true, "250")]
    [InlineData("null", true, null)]
    public async Task ALimitOfZeroOrLess_IsRefused_AndOnlyNullTakesItAway(string value, bool isAccepted, string expected)
    {
        // Arrange
        var site = new SiteSettings();
        var service = new Mock<ISiteService>();

        site.Put(new BankDebitSettings { MaxAmount = 500m });
        service.Setup(entry => entry.LoadSiteSettingsAsync()).ReturnsAsync(site);
        service.Setup(entry => entry.UpdateSiteSettingsAsync(It.IsAny<ISite>())).Returns(Task.CompletedTask);

        // Act
        var errors = await RecipeRoundTrip.RunAsync(new BankDebitSettingsRecipeStep(service.Object), new JsonObject
        {
            ["name"] = BankDebitsConstants.SettingsRecipeStep,
            ["MaxAmount"] = JsonNode.Parse(value),
        });

        // Assert
        Assert.Equal(isAccepted, errors.Count == 0);
        Assert.Equal(expected is null ? null : decimal.Parse(expected, System.Globalization.CultureInfo.InvariantCulture), site.GetOrCreate<BankDebitSettings>().MaxAmount);
    }

    [Fact]
    public void AStoredLimitOfZero_AllowsNothing()
        => Assert.Equal(0m, new BankDebitSettings { MaxAmount = 0m }.Normalized().MaxAmount);
}
