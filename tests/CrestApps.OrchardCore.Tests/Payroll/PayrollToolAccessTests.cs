using System.Security.Claims;
using System.Text.Json;
using CrestApps.Core.AI.Tooling;
using CrestApps.Core.Security;
using CrestApps.OrchardCore.Payroll;
using CrestApps.OrchardCore.Payroll.AI;
using CrestApps.OrchardCore.Payroll.AI.Access;
using CrestApps.OrchardCore.Payroll.Core.Services;
using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.Tests.AI.Access;
using CrestApps.OrchardCore.Tests.Calendars;
using Microsoft.Extensions.DependencyInjection;
using Moq;

namespace CrestApps.OrchardCore.Tests.Payroll;

/// <summary>
/// Who may call the tool that compares a pay run with the one before it: whoever may view the pay runs of the run's
/// employer, as on the pay run's page.
/// </summary>
public sealed class PayrollToolAccessTests
{
    private const string OtherEmployerId = "fabrikam";

    [Fact]
    public async Task ComparingAPayRun_NeedsToViewThePayRunsOfItsEmployer()
    {
        // Arrange
        await using var harness = await PayRunTests.CreateHarnessAsync();
        var setup = await PayRunTests.SetUpAsync(harness);

        // Act
        var everyEmployer = await DecideAsync(harness, Viewer(), setup.RunNumber);
        var thisEmployer = await DecideAsync(harness, Viewer(setup.EmployerId), setup.RunNumber);
        var asANumber = await DecideAsync(harness, Viewer(setup.EmployerId), JsonElement.Parse(setup.RunNumber));
        var otherEmployer = await DecideAsync(harness, Viewer(OtherEmployerId), setup.RunNumber);
        var nobody = await DecideAsync(harness, CalendarTestHarness.User("clerk"), setup.RunNumber);
        var missing = await DecideAsync(harness, Viewer(), "999999");
        var unnamed = await DecideAsync(harness, Viewer(), null);

        // Assert
        Assert.True(everyEmployer.IsAllowed);
        Assert.True(thisEmployer.IsAllowed);
        Assert.True(asANumber.IsAllowed);
        Assert.False(otherEmployer.IsAllowed);
        Assert.False(nobody.IsAllowed);
        Assert.False(missing.IsAllowed);
        Assert.Equal(otherEmployer.Reason.Replace($"numbered {setup.RunNumber}.", "numbered 999999.", StringComparison.Ordinal), missing.Reason);
        Assert.False(unnamed.IsAllowed);
        Assert.StartsWith("The run argument is required", unnamed.Reason, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ComparingAPayRun_WhoseNumberTwoEmployersShare_NeedsToViewThePayRunsOfBoth()
    {
        // Arrange
        await using var harness = await PayRunTests.CreateHarnessAsync();
        var setup = await PayRunTests.SetUpAsync(harness);

        await harness.RunAsync(async services => await services.GetRequiredService<PayRunStore>().CreateAsync(new PayRun
        {
            ItemId = "fabrikam-run",
            EmployerId = OtherEmployerId,
            Number = setup.RunNumber,
            PayDate = new DateOnly(2026, 11, 20),
        }));

        // Act
        var first = await DecideAsync(harness, Viewer(setup.EmployerId), setup.RunNumber);
        var second = await DecideAsync(harness, Viewer(OtherEmployerId), setup.RunNumber);
        var both = await DecideAsync(harness, Viewer(setup.EmployerId, OtherEmployerId), setup.RunNumber);

        // Assert
        Assert.False(first.IsAllowed);
        Assert.False(second.IsAllowed);
        Assert.True(both.IsAllowed);
    }

    [Fact]
    public async Task AUserWhoMayViewThePayRunsOfOneEmployer_MayPickTheTool()
    {
        // Arrange
        await using var harness = await PayRunTests.CreateHarnessAsync();
        var setup = await PayRunTests.SetUpAsync(harness);

        // Act
        var (viewer, clerk) = await harness.RunAsync(async services =>
        {
            var policy = ActivatorUtilities.CreateInstance<ViewPayRunPolicy>(services);

            return (await policy.CanOfferAsync(Viewer(setup.EmployerId)), await policy.CanOfferAsync(CalendarTestHarness.User("clerk")));
        }, commit: false);

        // Assert
        Assert.True(viewer);
        Assert.False(clerk);
    }

    // A user who may view the pay runs of the employers, or of every employer when none is named.
    private static ClaimsPrincipal Viewer(params string[] employerIds)
    {
        var permissions = employerIds
            .Select(employerId => PayrollPermissionTemplates.For(PayrollPermissions.ViewPayRuns, employerId).Name)
            .DefaultIfEmpty(PayrollPermissions.ViewPayRuns.Name)
            .ToArray();

        return CalendarTestHarness.User("viewer", permissions);
    }

    private static Task<AIToolAccessDecision> DecideAsync(CalendarTestHarness harness, ClaimsPrincipal user, object run)
        => harness.RunAsync(services => AIToolAccessTestServices.DecideAsync(PayRunChangesTool.ToolName, new CallerServices(services, user), new() { ["run"] = run }), commit: false);

    // The scope's services, with the caller the rule checks.
    private sealed class CallerServices : IServiceProvider
    {
        private readonly IServiceProvider _services;
        private readonly IUserAccessor _accessor;

        public CallerServices(IServiceProvider services, ClaimsPrincipal user)
        {
            _services = services;
            _accessor = Mock.Of<IUserAccessor>(accessor => accessor.User == user);
        }

        public object GetService(Type serviceType)
            => serviceType == typeof(IUserAccessor) ? _accessor : _services.GetService(serviceType);
    }
}
