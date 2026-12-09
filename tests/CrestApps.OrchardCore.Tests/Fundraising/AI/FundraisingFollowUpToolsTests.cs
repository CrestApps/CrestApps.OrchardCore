using CrestApps.OrchardCore.Fundraising.AI;
using CrestApps.OrchardCore.Fundraising.Models;
using CrestApps.OrchardCore.Fundraising.Services;
using CrestApps.OrchardCore.Tests.Agent;
using CrestApps.OrchardCore.Tests.Products.AI;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using OrchardCore.ContentManagement;
using OrchardCore.Contents;

namespace CrestApps.OrchardCore.Tests.Fundraising.AI;

/// <summary>
/// <c>saveFundraisingCampaignSettings</c> (issue #1412, M3) changes a campaign with its card's rules
/// (<see cref="FundraisingCampaignRules"/>) and <c>EditContent</c> on the campaign; <c>listMyDonations</c> (M6) lists only the
/// signed-in donor's own donations with their receipt links, as the account's Donations page does.
/// </summary>
public sealed class FundraisingFollowUpToolsTests
{
    [Fact]
    public async Task SaveCampaignSettings_StoresTheSettingsAsTheCardDoes()
    {
        // Arrange
        var harness = new CatalogToolHarness(nameof(FundraisingCampaignPart));

        // Act
        var json = CatalogToolHarness.Read(await AgentToolTestContext.InvokeAsync(new SaveFundraisingCampaignSettingsTool(), harness.Build(), new()
        {
            ["campaignId"] = "gadget",
            ["goal"] = 5000m,
            ["suggestedAmounts"] = new[] { 50m, 10m, 50m, 25m },
            ["minimumAmount"] = 0m,
            ["endsAt"] = "2027-03-31T18:00",
            ["taxDeductible"] = false,
        }));

        // Assert
        var part = harness.Product.GetOrCreate<FundraisingCampaignPart>();

        Assert.Equal(5000m, part.Goal);
        Assert.Equal([10m, 25m, 50m], part.SuggestedAmounts);
        Assert.Equal(FundraisingCampaignRules.DefaultMinimumAmount, part.MinimumAmount);
        Assert.Equal(new DateTime(2027, 3, 31, 18, 0, 0, DateTimeKind.Utc), part.EndsUtc);
        Assert.False(part.TaxDeductible);
        Assert.Equal(["update", "saveDraft"], harness.Actions);
        Assert.Equal("2027-03-31T18:00:00+00:00", json.GetProperty("endsAt").GetString());
    }

    [Theory]
    [InlineData("goal", -1, "goal must be a number of zero")]
    [InlineData("minimumAmount", -5, "minimumAmount must be a number of zero or more")]
    [InlineData("suggestedAmounts", 0, "every suggested amount must be a number more than zero")]
    [InlineData("suggestedAmounts", 7, "at most 6 suggested amounts")]
    public async Task SaveCampaignSettings_RefusesWhatTheCardRefuses(string field, int value, string expected)
    {
        // Arrange
        var harness = new CatalogToolHarness(nameof(FundraisingCampaignPart));
        object argument = field == "suggestedAmounts"
            ? (value == 0 ? new[] { 10m, 0m } : Enumerable.Range(1, value).Select(amount => (decimal)amount).ToArray())
            : (decimal)value;

        // Act
        var result = await AgentToolTestContext.InvokeAsync(new SaveFundraisingCampaignSettingsTool(), harness.Build(), new() { ["campaignId"] = "gadget", [field] = argument });

        // Assert
        Assert.Contains(expected, result);
        Assert.Empty(harness.Actions);
    }

    [Fact]
    public async Task SaveCampaignSettings_RefusesAProductThatIsNotACampaign_OrACallerWhoMayNotEditIt()
    {
        // Arrange
        var harness = new CatalogToolHarness();
        var campaign = new CatalogToolHarness(nameof(FundraisingCampaignPart));

        // Act
        var notACampaign = await AgentToolTestContext.InvokeAsync(new SaveFundraisingCampaignSettingsTool(), harness.Build(), new() { ["campaignId"] = "gadget", ["goal"] = 10m });
        var refused = await AgentToolTestContext.InvokeAsync(new SaveFundraisingCampaignSettingsTool(), campaign.Build(authorize: (permission, _) => permission.Name != CommonPermissions.EditContent.Name), new() { ["campaignId"] = "gadget", ["goal"] = 10m });
        var anonymous = await AgentToolTestContext.InvokeAsync(new SaveFundraisingCampaignSettingsTool(), campaign.Build(signedIn: false), new() { ["campaignId"] = "gadget", ["goal"] = 10m });

        // Assert
        Assert.Contains("has no Fundraising campaign part", notACampaign);
        Assert.Equal(FundraisingAIToolBase.NotAllowedMessage, refused);
        Assert.Equal(FundraisingAIToolBase.NotAllowedMessage, anonymous);
        Assert.Empty(harness.Actions);
        Assert.Empty(campaign.Actions);
    }

    [Fact]
    public async Task ListMyDonations_ListsOnlyTheSignedInDonorsDonations_WithTheirReceiptLinks()
    {
        // Arrange
        var store = new Mock<IDonationStore>();
        store.Setup(value => value.ListByDonorAsync(AgentToolTestContext.UserId, It.IsAny<CancellationToken>())).ReturnsAsync(
        [
            new Donation { ItemId = "d1", DonorUserId = AgentToolTestContext.UserId, CampaignTitle = "Library", Amount = 25m, Currency = "USD", ReceiptNumber = "R-1", CreatedUtc = new DateTime(2026, 11, 2, 10, 0, 0, DateTimeKind.Utc) },
            new Donation { ItemId = "d2", DonorUserId = AgentToolTestContext.UserId, CampaignTitle = "Park", Amount = 40m, Currency = "USD", ReceiptNumber = "R-2", Refunded = 40m, CreatedUtc = new DateTime(2026, 11, 20, 10, 0, 0, DateTimeKind.Utc) },
            new Donation { ItemId = "d3", DonorUserId = "someone-else", DonorEmail = "other@example.com", CampaignTitle = "Park", Amount = 99m, Currency = "USD", ReceiptNumber = "R-3" },
        ]);
        var services = new CatalogToolHarness().Build(configure: collection => collection.AddSingleton(store.Object));

        // Act
        var json = CatalogToolHarness.Read(await AgentToolTestContext.InvokeAsync(new ListMyDonationsTool(), services, []));

        // Assert
        var items = json.GetProperty("items");

        Assert.Equal(2, json.GetProperty("total").GetInt32());
        Assert.Equal(["d2", "d1"], items.EnumerateArray().Select(item => item.GetProperty("id").GetString()));
        Assert.True(items[0].GetProperty("fullyRefunded").GetBoolean());
        Assert.Equal("/account/donations/d1/receipt", items[1].GetProperty("receiptUrl").GetString());
        Assert.Equal("/account/donations", json.GetProperty("donationsUrl").GetString());
        Assert.DoesNotContain("R-3", json.ToString());
        Assert.DoesNotContain("other@example.com", json.ToString());
        store.Verify(value => value.ListByDonorAsync(It.Is<string>(id => id != AgentToolTestContext.UserId), It.IsAny<CancellationToken>()), Times.Never());
    }

    [Fact]
    public async Task ListMyDonations_RefusesAVisitorWhoIsNotSignedIn()
    {
        // Arrange
        var store = new Mock<IDonationStore>();
        var services = new CatalogToolHarness().Build(signedIn: false, configure: collection => collection.AddSingleton(store.Object));

        // Act
        var result = await AgentToolTestContext.InvokeAsync(new ListMyDonationsTool(), services, []);

        // Assert
        Assert.Equal(FundraisingAIToolBase.NotAllowedMessage, result);
        Assert.Empty(store.Invocations);
    }
}
