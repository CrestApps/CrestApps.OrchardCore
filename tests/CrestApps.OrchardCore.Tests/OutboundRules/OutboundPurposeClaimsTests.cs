using System.Security.Claims;
using System.Text.Json.Nodes;
using CrestApps.Core.Models;
using CrestApps.OrchardCore.Consent;
using CrestApps.OrchardCore.Consent.Core.Services;
using CrestApps.OrchardCore.Omnichannel.Core.Models;
using CrestApps.OrchardCore.Omnichannel.Managements.Drivers;
using CrestApps.OrchardCore.Omnichannel.Managements.Handlers;
using CrestApps.OrchardCore.OutboundRules.Core.Services;
using CrestApps.OrchardCore.OutboundRules.Core.ViewModels;
using CrestApps.OrchardCore.Tests.Agent;
using CrestApps.OrchardCore.Tests.Doubles;
using CrestApps.OrchardCore.Tests.Telephony.Doubles;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Moq;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Tests.OutboundRules;

/// <summary>
/// Saying that calls and texts aren't marketing loosens the rules, so it needs a permission and keeps a name.
/// </summary>
public sealed class OutboundPurposeClaimsTests
{
    private static readonly DateTime _now = new(2027, 1, 4, 15, 0, 0, DateTimeKind.Utc);
    private static readonly DateTime _before = new(2026, 12, 1, 9, 0, 0, DateTimeKind.Utc);

    [Fact]
    public async Task SomebodyWhoManagesTheRules_ClaimsAPurpose_AndIsNamed()
    {
        // Arrange
        var campaign = new OmnichannelCampaign();

        // Act
        var context = await SaveAsync(campaign, ConsentPurposes.Informational, mayClaim: true);

        // Assert
        Assert.True(context.IsValid);
        Assert.Equal((ConsentPurposes.Informational, "user-1", _now), (campaign.ContactPurpose, campaign.ContactPurposeSetBy, campaign.ContactPurposeSetUtc));
    }

    [Fact]
    public async Task SomebodyElse_CannotClaimOne()
    {
        // Arrange
        var campaign = new OmnichannelCampaign();

        // Act
        var context = await SaveAsync(campaign, ConsentPurposes.Transactional, mayClaim: false);

        // Assert
        Assert.False(context.IsValid);
        Assert.Null(campaign.ContactPurpose);
    }

    [Fact]
    public async Task SomebodyElse_KeepsTheClaimThatIsThere_WithItsName()
    {
        // Arrange
        var campaign = Claimed();

        // Act
        var context = await SaveAsync(campaign, ConsentPurposes.Informational, mayClaim: false);

        // Assert
        Assert.True(context.IsValid);
        Assert.Equal((ConsentPurposes.Informational, "user-9", _before), (campaign.ContactPurpose, campaign.ContactPurposeSetBy, campaign.ContactPurposeSetUtc));
    }

    [Fact]
    public async Task Anybody_MayGoBackToMarketing()
    {
        // Arrange
        var campaign = Claimed();

        // Act
        var context = await SaveAsync(campaign, ConsentPurposes.Marketing, mayClaim: false);

        // Assert
        Assert.True(context.IsValid);
        Assert.Equal((null, null, null), (campaign.ContactPurpose, campaign.ContactPurposeSetBy, campaign.ContactPurposeSetUtc));
    }

    [Fact]
    public async Task APurposeOnlyThePlatformGives_IsRefused_ForEverybody()
    {
        // Arrange
        var campaign = new OmnichannelCampaign();

        // Act
        var context = await SaveAsync(campaign, ConsentPurposes.SecurityCode, mayClaim: true);

        // Assert
        Assert.False(context.IsValid);
        Assert.Null(campaign.ContactPurpose);
    }

    [Theory]
    [InlineData(true, 3)]
    [InlineData(false, 1)]
    public async Task TheField_OffersWhatThePersonMayChoose(bool mayClaim, int choices)
    {
        // Arrange
        var model = new OutboundPurposeViewModel();

        // Act
        await Claims(mayClaim).PopulateAsync(model, User(), current: null);

        // Assert
        Assert.Equal((ConsentPurposes.Marketing, choices, mayClaim), (model.ContactPurpose, model.Purposes.Count, model.CanClaim));
    }

    [Fact]
    public async Task ARecipeThatNamesNobody_NamesThePersonWhoRunsIt()
    {
        // Arrange
        var campaign = new OmnichannelCampaign();
        var data = new JsonObject { ["DisplayText"] = "Reminders", ["ContactPurpose"] = "informational" };

        // Act
        await Handler().InitializingAsync(new InitializingContext<OmnichannelCampaign>(campaign, data), TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal((ConsentPurposes.Informational, "user-1", _now), (campaign.ContactPurpose, campaign.ContactPurposeSetBy, campaign.ContactPurposeSetUtc));
    }

    [Fact]
    public async Task ARecipeWithAnUnknownPurpose_IsRefused()
    {
        // Arrange
        var context = new ValidatingContext<OmnichannelCampaign>(new OmnichannelCampaign { DisplayText = "Offers", ContactPurpose = "Friendly" });

        // Act
        await Handler().ValidatingAsync(context, TestContext.Current.CancellationToken);

        // Assert
        Assert.False(context.Result.Succeeded);
    }

    private static OmnichannelCampaign Claimed()
        => new()
        {
            ContactPurpose = ConsentPurposes.Informational,
            ContactPurposeSetBy = "user-9",
            ContactPurposeSetUtc = _before,
        };

    private static async Task<ModelStateDictionary> SaveAsync(OmnichannelCampaign campaign, string purpose, bool mayClaim)
    {
        var driver = new CampaignPurposeDisplayDriver(Claims(mayClaim), Accessor(), new PassThroughStringLocalizer<CampaignPurposeDisplayDriver>());
        var context = PostedFormUpdateModel.CreateContext(new OutboundPurposeViewModel { ContactPurpose = purpose });

        await driver.UpdateAsync(campaign, context);

        return context.Updater.ModelState;
    }

    private static OmnichannelCampaignHandler Handler()
        => new(Claims(mayClaim: false), Accessor(), Clock(), new PassThroughStringLocalizer<OmnichannelCampaignHandler>());

    private static OutboundPurposeClaims Claims(bool mayClaim)
        => new(
            new FakeAuthorizationService((permission, _) => mayClaim && permission.Name == "ManageOutboundRules"),
            new ConsentPurposeNames(new PassThroughStringLocalizer<ConsentPurposeNames>()),
            Clock());

    private static ClaimsPrincipal User()
        => new(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, "user-1")], "test"));

    private static HttpContextAccessor Accessor()
        => new() { HttpContext = new DefaultHttpContext { User = User() } };

    private static IClock Clock()
    {
        var clock = new Mock<IClock>();
        clock.SetupGet(value => value.UtcNow).Returns(_now);

        return clock.Object;
    }
}
