using System.Text.Json;
using CrestApps.OrchardCore.Psa.Analytics;
using CrestApps.OrchardCore.Psa.Analytics.Insights;
using CrestApps.OrchardCore.Psa.Analytics.Services;
using CrestApps.OrchardCore.Tests.Doubles;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using OrchardCore.DataSources;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Tests.Modules.Psa.Analytics;

/// <summary>
/// Who may change an insight card, which everyone shares: a person with Manage PSA insights who sees every reason of it.
/// Seeing a card is not enough, and neither is the permission on a card the person sees in part.
/// </summary>
public sealed class PsaInsightAccessTests
{
    [Fact]
    public async Task CanManageAsync_APersonWhoOnlyViews_SeesTheCardButMayNotChangeIt()
    {
        // Arrange
        var access = Access(PsaAnalyticsPermissions.ViewPsaAnalytics, PsaAnalyticsPermissions.ViewPsaFinancials);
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
        var access = Access(PsaAnalyticsPermissions.ViewPsaAnalytics, PsaAnalyticsPermissions.ViewPsaFinancials, PsaAnalyticsPermissions.ManagePsaInsights);
        var card = Card();

        // Act
        var visible = await access.FilterAsync(TestSecurity.User("pat"), card, TestContext.Current.CancellationToken);

        // Assert: the answer is on the copy, never on the stored card, and is not kept with it.
        Assert.True(visible.CanManage);
        Assert.True(await access.CanManageAsync(TestSecurity.User("pat"), card, TestContext.Current.CancellationToken));
        Assert.False(card.CanManage);
        Assert.DoesNotContain(nameof(PsaInsight.CanManage), JsonSerializer.Serialize(visible), StringComparison.Ordinal);
    }

    [Fact]
    public async Task CanManageAsync_AManagerWhoSeesPartOfTheCard_MayNotChangeIt()
    {
        // Arrange: no right to the PSA's money, so the loss is hidden.
        var access = Access(PsaAnalyticsPermissions.ViewPsaAnalytics, PsaAnalyticsPermissions.ManagePsaInsights);
        var card = Card();

        // Act
        var visible = await access.FilterAsync(TestSecurity.User("pat"), card, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(PsaInsightReasons.EndingWithoutRenewal, Assert.Single(visible.Reasons).Code);
        Assert.False(visible.CanManage);
        Assert.False(await access.CanManageAsync(TestSecurity.User("pat"), card, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task CanManageAsync_AManagerWhoSeesFewerTicketsThanWereCounted_MayNotChangeIt()
    {
        // Arrange: a reason counted from tickets of which the person sees none.
        var access = Access(PsaAnalyticsPermissions.ViewPsaAnalytics, PsaAnalyticsPermissions.ViewPsaFinancials, PsaAnalyticsPermissions.ManagePsaInsights);
        var card = Card();
        card.Reasons.Add(new PsaInsightReason { Code = PsaInsightReasons.RisingTickets, Severity = PsaInsightSeverity.Medium, Tickets = new PsaInsightTicketEvidence { AccountId = "contoso", Count = 4 } });

        // Act and assert
        Assert.False(await access.CanManageAsync(TestSecurity.User("pat"), card, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task CanManageAsync_WithoutTheRightToSeeCards_MayNotChangeIt()
    {
        // Arrange
        var access = Access(PsaAnalyticsPermissions.ManagePsaInsights);

        // Act and assert
        Assert.False(await access.CanManageAsync(TestSecurity.User("pat"), Card(), TestContext.Current.CancellationToken));
        Assert.False(await access.CanManageAsync(TestSecurity.User("pat")));
    }

    [Fact]
    public void ExplainingACard_NeedsTheRightToChangeIt()
    {
        // Arrange: an accepted explanation shows on the shared card.
        var kind = new PsaInsightExplanationKind(null, null, null, null, null);

        // Act and assert
        Assert.Same(PsaAnalyticsPermissions.ManagePsaInsights, kind.ToolPermission);
    }

    private static PsaInsightAccess Access(params Permission[] grants)
        => new(
            TestSecurity.Granting(grants),
            new PsaKpiDataLoader(Mock.Of<IDataSourceManager>(), new ServiceCollection().BuildServiceProvider(), NullLogger<PsaKpiDataLoader>.Instance));

    private static PsaInsight Card()
        => new()
        {
            ItemId = "card-1",
            SubjectKind = PsaInsightSubjects.Account,
            SubjectId = "contoso",
            Reasons =
            [
                new PsaInsightReason { Code = PsaInsightReasons.EndingWithoutRenewal, Severity = PsaInsightSeverity.Medium },
                new PsaInsightReason { Code = PsaInsightReasons.NegativeMargin, Severity = PsaInsightSeverity.High, Financial = true },
            ],
        };
}
