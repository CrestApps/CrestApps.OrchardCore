using System.Text.Json;
using CrestApps.OrchardCore.ProfessionalServices.Analytics;
using CrestApps.OrchardCore.ProfessionalServices.Analytics.Insights;
using CrestApps.OrchardCore.ProfessionalServices.Analytics.Services;
using CrestApps.OrchardCore.Tests.Doubles;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using OrchardCore.DataSources;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Tests.Modules.ProfessionalServices.Analytics;

/// <summary>
/// Who may change an insight card, which everyone shares: a person with Manage professional services insights who sees every reason of it.
/// Seeing a card is not enough, and neither is the permission on a card the person sees in part.
/// </summary>
public sealed class ProfessionalServicesInsightAccessTests
{
    [Fact]
    public async Task CanManageAsync_APersonWhoOnlyViews_SeesTheCardButMayNotChangeIt()
    {
        // Arrange
        var access = Access(ProfessionalServicesAnalyticsPermissions.ViewProfessionalServicesAnalytics, ProfessionalServicesAnalyticsPermissions.ViewProfessionalServicesFinancials);
        var card = Card();

        // Act
        var visible = await access.FilterAsync(TestSecurity.User("pat"), card, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(2, visible.Reasons.Count);
        Assert.False(visible.CanManage);
        Assert.False(await access.CanManageAsync(TestSecurity.User("pat"), card, TestContext.Current.CancellationToken));
        Assert.False(await access.CanManageAsync(TestSecurity.User("pat")));
    }

    [Fact]
    public async Task CanManageAsync_AManagerWhoSeesEveryReason_MayChangeIt()
    {
        // Arrange
        var access = Access(ProfessionalServicesAnalyticsPermissions.ViewProfessionalServicesAnalytics, ProfessionalServicesAnalyticsPermissions.ViewProfessionalServicesFinancials, ProfessionalServicesAnalyticsPermissions.ManageProfessionalServicesInsights);
        var card = Card();

        // Act
        var visible = await access.FilterAsync(TestSecurity.User("pat"), card, TestContext.Current.CancellationToken);

        // Assert: the answer is on the copy, never on the stored card, and is not kept with it.
        Assert.True(visible.CanManage);
        Assert.True(await access.CanManageAsync(TestSecurity.User("pat"), card, TestContext.Current.CancellationToken));
        Assert.False(card.CanManage);
        Assert.DoesNotContain(nameof(ProfessionalServicesInsight.CanManage), JsonSerializer.Serialize(visible), StringComparison.Ordinal);
    }

    [Fact]
    public async Task CanManageAsync_AManagerWhoSeesPartOfTheCard_MayNotChangeIt()
    {
        // Arrange: no right to the professional services money, so the loss is hidden.
        var access = Access(ProfessionalServicesAnalyticsPermissions.ViewProfessionalServicesAnalytics, ProfessionalServicesAnalyticsPermissions.ManageProfessionalServicesInsights);
        var card = Card();

        // Act
        var visible = await access.FilterAsync(TestSecurity.User("pat"), card, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(ProfessionalServicesInsightReasons.EndingWithoutRenewal, Assert.Single(visible.Reasons).Code);
        Assert.False(visible.CanManage);
        Assert.False(await access.CanManageAsync(TestSecurity.User("pat"), card, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task CanManageAsync_AManagerWhoSeesFewerTicketsThanWereCounted_MayNotChangeIt()
    {
        // Arrange: a reason counted from tickets of which the person sees none.
        var access = Access(ProfessionalServicesAnalyticsPermissions.ViewProfessionalServicesAnalytics, ProfessionalServicesAnalyticsPermissions.ViewProfessionalServicesFinancials, ProfessionalServicesAnalyticsPermissions.ManageProfessionalServicesInsights);
        var card = Card();
        card.Reasons.Add(new ProfessionalServicesInsightReason { Code = ProfessionalServicesInsightReasons.RisingTickets, Severity = ProfessionalServicesInsightSeverity.Medium, Tickets = new ProfessionalServicesInsightTicketEvidence { AccountId = "contoso", Count = 4 } });

        // Act and assert
        Assert.False(await access.CanManageAsync(TestSecurity.User("pat"), card, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task CanManageAsync_WithoutTheRightToSeeCards_MayNotChangeIt()
    {
        // Arrange
        var access = Access(ProfessionalServicesAnalyticsPermissions.ManageProfessionalServicesInsights);

        // Act and assert
        Assert.False(await access.CanManageAsync(TestSecurity.User("pat"), Card(), TestContext.Current.CancellationToken));
        Assert.False(await access.CanManageAsync(TestSecurity.User("pat")));
    }

    [Fact]
    public void ExplainingACard_NeedsTheRightToChangeIt()
    {
        // Arrange: an accepted explanation shows on the shared card.
        var kind = new ProfessionalServicesInsightExplanationKind(null, null, null, null, null);

        // Act and assert
        Assert.Same(ProfessionalServicesAnalyticsPermissions.ManageProfessionalServicesInsights, kind.ToolPermission);
    }

    private static ProfessionalServicesInsightAccess Access(params Permission[] grants)
        => new(
            TestSecurity.Granting(grants),
            new ProfessionalServicesKpiDataLoader(Mock.Of<IDataSourceManager>(), new ServiceCollection().BuildServiceProvider(), NullLogger<ProfessionalServicesKpiDataLoader>.Instance));

    private static ProfessionalServicesInsight Card()
        => new()
        {
            ItemId = "card-1",
            SubjectKind = ProfessionalServicesInsightSubjects.Account,
            SubjectId = "contoso",
            Reasons =
            [
                new ProfessionalServicesInsightReason { Code = ProfessionalServicesInsightReasons.EndingWithoutRenewal, Severity = ProfessionalServicesInsightSeverity.Medium },
                new ProfessionalServicesInsightReason { Code = ProfessionalServicesInsightReasons.NegativeMargin, Severity = ProfessionalServicesInsightSeverity.High, Financial = true },
            ],
        };
}
