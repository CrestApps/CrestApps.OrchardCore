using CrestApps.OrchardCore.AgenticCommerce.Migrations;
using CrestApps.OrchardCore.Calendars.Core.Services;
using CrestApps.OrchardCore.Calendars.Migrations;
using CrestApps.OrchardCore.Orders.Migrations;
using CrestApps.OrchardCore.Tests.Checkout;
using CrestApps.OrchardCore.Workforce.Core.Services;
using CrestApps.OrchardCore.Workforce.Migrations;
using CrestApps.OrchardCore.YesSql.Core.Upgrades;

namespace CrestApps.OrchardCore.Tests.Upgrades;

/// <summary>
/// Issue #1802: a site that ran the version whose work was in a deferred task can't tell whether the task finished. A new
/// version asks every site for the resumable step, so one whose task was lost is repaired, and one whose task finished has
/// nothing left to save.
/// </summary>
public sealed class FeedTokenAndIndexMigrationsTests
{
    private readonly ResumableStepsDocument _document = new();

    [Fact]
    public async Task ACalendarsSite_ThatRanTheDeferredTask_AsksForTheStep()
    {
        // Act
        var before = CalendarMigrations.UpdateFrom4();
        var after = await new CalendarMigrations(Steps()).UpdateFrom5Async();

        // Assert
        Assert.Equal(5, before);
        Assert.Equal(6, after);
        Assert.Equal([CalendarFeedTokenBackfill.StepName], _document.Pending.Keys);
    }

    [Fact]
    public async Task APortalSite_ThatRanTheDeferredTask_AsksForTheStep()
    {
        // Act
        var before = PortalMigrations.UpdateFrom3();
        var after = await new PortalMigrations(Steps()).UpdateFrom4Async();

        // Assert
        Assert.Equal(4, before);
        Assert.Equal(5, after);
        Assert.Equal([WorkerFeedTokenBackfill.StepName], _document.Pending.Keys);
    }

    [Fact]
    public async Task AnAgenticCommerceSite_ThatRanTheDeferredTask_AsksForBothSteps()
    {
        // Act
        var after = await new AgenticCommerceMigrations(Steps()).UpdateFrom2Async();

        // Assert
        Assert.Equal(3, after);
        Assert.Equal([AgentCheckoutOriginsStep.StepName, AgentPlatformHostsStep.StepName], _document.Pending.Keys.Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task EveryOrdersSite_AsksForTheStepOnce()
    {
        // Act
        var version = await new UnpaidOrderBudgetsMigrations(Steps()).CreateAsync();

        // Assert
        Assert.Equal(1, version);
        Assert.Equal([UnpaidOrderBudgetsStep.StepName], _document.Pending.Keys);
    }

    private ResumableSteps Steps()
        => CheckoutMigrationTestHelper.Steps(_document);
}
