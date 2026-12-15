using CrestApps.OrchardCore.Assets.Models;
using CrestApps.OrchardCore.Assets.Services;
using CrestApps.OrchardCore.Tests.Doubles;
using CrestApps.OrchardCore.Tickets.Changes.Services;
using CrestApps.OrchardCore.Tickets.Models;

namespace CrestApps.OrchardCore.Tests.Tickets;

/// <summary>
/// Changes and assets show their states, categories and kinds by name, never by the enum's identifier.
/// </summary>
public sealed class ServiceDeskNamesTests
{
    [Fact]
    public void ChangeNames_NameEveryStateInWords()
    {
        // Arrange
        var S = RecipeRoundTrip.Localizer<ServiceDeskNamesTests>();

        // Act and assert
        Assert.Equal("Awaiting approval", ChangeNames.Of(S, ChangeState.AwaitingApproval));
        Assert.Equal("Backed out", ChangeNames.Of(S, ChangeState.BackedOut));
        Assert.All(Enum.GetValues<ChangeState>(), state => Assert.DoesNotMatch("[a-z][A-Z]", ChangeNames.Of(S, state)));
        Assert.All(Enum.GetValues<ChangeType>(), type => Assert.DoesNotMatch("[a-z][A-Z]", ChangeNames.Of(S, type)));
        Assert.All(Enum.GetValues<ChangeRisk>(), risk => Assert.DoesNotMatch("[a-z][A-Z]", ChangeNames.Of(S, risk)));
    }

    [Fact]
    public void AssetNames_NameEveryValueInWords()
    {
        // Arrange
        var S = RecipeRoundTrip.Localizer<ServiceDeskNamesTests>();

        // Act and assert
        Assert.Equal("In service", AssetNames.Of(S, AssetStatus.InService));
        Assert.Equal("Out of service", AssetNames.Of(S, AssetStatus.OutOfService));
        Assert.Equal("Customer unit", AssetNames.Of(S, AssetCategory.CustomerUnit));
        Assert.Equal("Yes or no", AssetNames.Of(S, AssetAttributeKind.YesNo));
        Assert.All(Enum.GetValues<AssetStatus>(), value => Assert.DoesNotMatch("[a-z][A-Z]", AssetNames.Of(S, value)));
        Assert.All(Enum.GetValues<AssetLifecycleState>(), value => Assert.DoesNotMatch("[a-z][A-Z]", AssetNames.Of(S, value)));
        Assert.All(Enum.GetValues<AssetCategory>(), value => Assert.DoesNotMatch("[a-z][A-Z]", AssetNames.Of(S, value)));
        Assert.All(Enum.GetValues<AssetAttributeKind>(), value => Assert.DoesNotMatch("[a-z][A-Z]", AssetNames.Of(S, value)));
    }

    [Fact]
    public void AssetChoices_PostTheEnumNameAndShowTheWords()
    {
        // Arrange
        var S = RecipeRoundTrip.Localizer<ServiceDeskNamesTests>();

        // Act
        var choices = AssetNames.Choices<AssetStatus>(S, AssetNames.Of);

        // Assert
        Assert.Contains(choices, choice => choice.Value == nameof(AssetStatus.OutOfService) && choice.Text == "Out of service");
    }
}
