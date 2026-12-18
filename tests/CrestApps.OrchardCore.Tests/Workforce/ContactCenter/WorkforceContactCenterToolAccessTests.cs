using System.Security.Claims;
using CrestApps.Core.AI.Tooling;
using CrestApps.Core.Security;
using CrestApps.OrchardCore.Staff.Models;
using CrestApps.OrchardCore.Teams.Models;
using CrestApps.OrchardCore.Tests.AI.Access;
using CrestApps.OrchardCore.Tests.Calendars;
using CrestApps.OrchardCore.Workforce;
using CrestApps.OrchardCore.Workforce.ContactCenter.AI;
using CrestApps.OrchardCore.Workforce.ContactCenter.Indexes;
using CrestApps.OrchardCore.Workforce.ContactCenter.Models;
using CrestApps.OrchardCore.Workforce.ContactCenter.Services;
using Microsoft.Extensions.DependencyInjection;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.Tests.Workforce.ContactCenter;

/// <summary>
/// Who may call the adherence tools: a manager with the permission of the Adherence pages, for the teams they manage. Maya
/// manages Sales, where Ana works, and not Billing, where Ben works.
/// </summary>
public sealed class WorkforceContactCenterToolAccessTests
{
    [Theory]
    [InlineData(OutOfAdherenceTool.ToolName, "ViewWorkforceAdherence")]
    [InlineData(GetAdherenceDayTool.ToolName, "ViewWorkforceAdherence")]
    [InlineData(ListAdherenceExceptionsTool.ToolName, "ViewWorkforceAdherence")]
    [InlineData(AddAdherenceExceptionTool.ToolName, "ManageWorkforceAdherence")]
    [InlineData(DeleteAdherenceExceptionTool.ToolName, "ManageWorkforceAdherence")]
    public async Task AnAdherenceTool_NeedsThePermissionOfItsPage(string toolName, string permissionName)
    {
        // Arrange
        await using var setup = await SetupAsync();
        var arguments = new Dictionary<string, object>
        {
            ["teamName"] = "Sales",
            ["workerId"] = setup.Ana.ItemId,
            ["exceptionId"] = "ana-exception",
        };

        // Act
        var allowed = await DecideAsync(setup, toolName, Maya(permissionName), arguments);
        var refused = await DecideAsync(setup, toolName, Maya(WorkforcePermissions.ManageForecasts.Name), arguments);

        // Assert
        Assert.True(allowed.IsAllowed);
        Assert.False(refused.IsAllowed);
    }

    [Theory]
    [InlineData(AddAdherenceExceptionTool.ToolName)]
    [InlineData(DeleteAdherenceExceptionTool.ToolName)]
    public async Task ChangingAnException_NeedsMoreThanSeeingAdherence(string toolName)
    {
        // Arrange
        await using var setup = await SetupAsync();

        // Act
        var decision = await DecideAsync(setup, toolName, Maya(WorkforcePermissions.ViewAdherence.Name), new()
        {
            ["workerId"] = setup.Ana.ItemId,
            ["exceptionId"] = "ana-exception",
        });

        // Assert
        Assert.False(decision.IsAllowed);
    }

    [Theory]
    [InlineData(OutOfAdherenceTool.ToolName)]
    [InlineData(ListAdherenceExceptionsTool.ToolName)]
    public async Task AListOfTeams_WorksForTheCallersTeams(string toolName)
    {
        // Arrange
        await using var setup = await SetupAsync();
        var maya = Maya(WorkforcePermissions.ViewAdherence.Name);

        // Act
        var own = await DecideAsync(setup, toolName, maya, new() { ["teamName"] = "Sales" });
        var foreign = await DecideAsync(setup, toolName, maya, new() { ["teamName"] = "Billing" });
        var missing = await DecideAsync(setup, toolName, maya, new() { ["teamName"] = "Nobody" });
        var unnamed = await DecideAsync(setup, toolName, maya);
        var everyone = await DecideAsync(setup, toolName, CalendarTestHarness.User("boss", WorkforcePermissions.ManageAllWorkforce.Name));

        // Assert
        Assert.True(own.IsAllowed);
        Assert.False(unnamed.IsAllowed);
        Assert.True(everyone.IsAllowed);
        AssertSameRefusal(foreign, missing);
    }

    [Theory]
    [InlineData(GetAdherenceDayTool.ToolName)]
    [InlineData(ListAdherenceExceptionsTool.ToolName)]
    [InlineData(AddAdherenceExceptionTool.ToolName)]
    public async Task AToolForAWorker_WorksForTheCallersWorkers(string toolName)
    {
        // Arrange
        await using var setup = await SetupAsync();
        var maya = Maya(WorkforcePermissions.ManageAdherence.Name);

        // Act
        var own = await DecideAsync(setup, toolName, maya, new() { ["workerId"] = setup.Ana.ItemId });
        var foreign = await DecideAsync(setup, toolName, maya, new() { ["workerId"] = setup.Ben.ItemId });
        var missing = await DecideAsync(setup, toolName, maya, new() { ["workerId"] = "missing" });

        // Assert
        Assert.True(own.IsAllowed);
        AssertSameRefusal(foreign, missing);
    }

    [Fact]
    public async Task TheExceptionsOfAWorker_AreNotOpenedByNamingAnOwnTeam()
    {
        // Arrange
        await using var setup = await SetupAsync();

        // Act
        var decision = await DecideAsync(setup, ListAdherenceExceptionsTool.ToolName, Maya(WorkforcePermissions.ViewAdherence.Name), new()
        {
            ["teamName"] = "Sales",
            ["workerId"] = setup.Ben.ItemId,
        });

        // Assert
        Assert.False(decision.IsAllowed);
    }

    [Fact]
    public async Task AnException_IsDeletedOnlyForTheCallersWorkers()
    {
        // Arrange
        await using var setup = await SetupAsync();
        var maya = Maya(WorkforcePermissions.ManageAdherence.Name);

        // Act
        var own = await DecideAsync(setup, DeleteAdherenceExceptionTool.ToolName, maya, new() { ["exceptionId"] = "ana-exception" });
        var foreign = await DecideAsync(setup, DeleteAdherenceExceptionTool.ToolName, maya, new() { ["exceptionId"] = "ben-exception" });
        var missing = await DecideAsync(setup, DeleteAdherenceExceptionTool.ToolName, maya, new() { ["exceptionId"] = "missing" });
        var unnamed = await DecideAsync(setup, DeleteAdherenceExceptionTool.ToolName, maya);

        // Assert
        Assert.True(own.IsAllowed);
        Assert.False(unnamed.IsAllowed);
        AssertSameRefusal(foreign, missing);
    }

    private static void AssertSameRefusal(AIToolAccessDecision first, AIToolAccessDecision second)
    {
        Assert.False(first.IsAllowed);
        Assert.False(second.IsAllowed);
        Assert.False(string.IsNullOrWhiteSpace(first.Reason));
        Assert.Equal(first.Reason, second.Reason);
    }

    private static ClaimsPrincipal Maya(string permissionName)
        => CalendarTestHarness.User("maya", permissionName);

    private static Task<AIToolAccessDecision> DecideAsync(Setup setup, string toolName, ClaimsPrincipal caller, Dictionary<string, object> arguments = null)
    {
        return setup.Harness.RunAsync(services =>
        {
            services.GetRequiredService<IUserAccessor>().User = caller;

            return AIToolAccessTestServices.DecideAsync(toolName, services, arguments);
        }, commit: false);
    }

    private static async Task<Setup> SetupAsync()
    {
        var harness = await WorkforceTests.CreateAsync(
            services =>
            {
                services.AddSingleton<IUserAccessor, CallerAccessor>();

                // Finding an exception needs the session only.
                services.AddScoped(provider => new AdherenceService(provider.GetRequiredService<ISession>(), null, null, null, null, null, null, null, null, null));
            },
            AdherenceIndexSchema.CreateAsync,
            [
                new AdherenceRuleSetIndexProvider(),
                new AdherenceExceptionIndexProvider(),
                new AdherenceDayIndexProvider(),
                new AdherenceAlertIndexProvider(),
            ]);

        var sales = await WorkforceTests.AddTeamAsync(harness, "Sales", TeamKind.Team);
        var billing = await WorkforceTests.AddTeamAsync(harness, "Billing", TeamKind.Team);
        var ana = await PlanningKit.AddMemberAsync(harness, "Ana", sales);
        var ben = await PlanningKit.AddMemberAsync(harness, "Ben", billing);

        await WorkforceTests.AddWorkerAsync(harness, "Maya", worker =>
        {
            worker.UserId = "maya";
            worker.TeamMemberships.Add(new TeamMembership { TeamId = sales.ItemId, Role = TeamMemberRole.Manager });
        });

        await harness.RunAsync(async services =>
        {
            var session = services.GetRequiredService<ISession>();

            await session.SaveAsync(new AdherenceException { ItemId = "ana-exception", WorkerId = ana.ItemId, TeamId = sales.ItemId }, collection: WorkforceConstants.CollectionName, cancellationToken: TestContext.Current.CancellationToken);
            await session.SaveAsync(new AdherenceException { ItemId = "ben-exception", WorkerId = ben.ItemId, TeamId = billing.ItemId }, collection: WorkforceConstants.CollectionName, cancellationToken: TestContext.Current.CancellationToken);
        });

        return new Setup(harness, ana, ben);
    }

    private sealed class CallerAccessor : IUserAccessor
    {
        public ClaimsPrincipal User { get; set; }
    }

    private sealed record Setup(CalendarTestHarness Harness, StaffMember Ana, StaffMember Ben) : IAsyncDisposable
    {
        public ValueTask DisposeAsync() => Harness.DisposeAsync();
    }
}
