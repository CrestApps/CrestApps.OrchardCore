using System.Text.Json.Nodes;
using CrestApps.OrchardCore.Calendars.Services;
using CrestApps.OrchardCore.Staff.Models;
using CrestApps.OrchardCore.Staff.Services;
using CrestApps.OrchardCore.Teams.Models;
using CrestApps.OrchardCore.Teams.Services;
using CrestApps.OrchardCore.Tests.Calendars;
using CrestApps.OrchardCore.Workforce;
using CrestApps.OrchardCore.Workforce.Models;
using CrestApps.OrchardCore.Workforce.Recipes;
using CrestApps.OrchardCore.Workforce.Services;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Recipes.Models;

namespace CrestApps.OrchardCore.Tests.Workforce;

/// <summary>
/// The Workforce recipe step: teams in tree order by name, workers matched by employee number with their teams by name,
/// activity codes by name, and a second run that updates instead of adding.
/// </summary>
public sealed class WorkforceRecipeTests
{
    [Fact]
    public async Task WorkforceStep_CreatesTheTreeAndWorkers_ThenUpdatesInPlace()
    {
        // Arrange
        await using var harness = await WorkforceTests.CreateAsync();
        var step = JsonNode.Parse("""
            {
              "name": "Workforce",
              "ActivityCodes": [ { "name": "Break", "code": "brk", "kind": "Break", "isPaid": true, "countsTowardCoverage": false } ],
              "Teams": [
                { "name": "Boston", "kind": "Site", "parentName": "East", "timeZoneId": "America/New_York" },
                { "name": "East", "kind": "Region" }
              ],
              "Workers": [
                { "displayName": "Ana Lopez", "employeeNumber": "E100", "employmentType": "PartTime",
                  "teamMemberships": [ { "teamName": "Boston", "role": "Manager" } ] }
              ]
            }
            """).AsObject();

        // Act
        var firstErrors = await RunAsync(harness, step);

        step["Workers"][0]["displayName"] = "Ana López";
        step["Teams"][1]["kind"] = "Organization";

        var secondErrors = await RunAsync(harness, step);

        // Assert
        Assert.Empty(firstErrors);
        Assert.Empty(secondErrors);

        await harness.RunAsync(async services =>
        {
            var tree = await services.GetRequiredService<ITeamManager>().ListTreeAsync();
            var (count, workers) = await services.GetRequiredService<IStaffMemberManager>().SearchAsync(new StaffQuery(), 0, 10);
            var codes = await services.GetRequiredService<IActivityCodeManager>().GetEnabledAsync();
            var boston = tree.Single(item => item.Team.Name == "Boston").Team;
            var calendar = await services.GetRequiredService<ICalendarService>().FindBySourceAsync(WorkforceConstants.Source, boston.ItemId);

            Assert.Equal(["East:0", "Boston:1"], tree.Select(item => $"{item.Team.Name}:{item.Depth}"));
            Assert.Equal(TeamKind.Organization, tree[0].Team.Kind);
            Assert.Equal(1, count);
            var worker = Assert.Single(workers);
            Assert.Equal("Ana López", worker.DisplayName);
            Assert.Equal(EmploymentType.PartTime, worker.EmploymentType);
            var membership = Assert.Single(worker.TeamMemberships);
            Assert.Equal(boston.ItemId, membership.TeamId);
            Assert.Equal(TeamMemberRole.Manager, membership.Role);
            Assert.NotNull(calendar);
            Assert.Equal("BRK", Assert.Single(codes, code => code.Name == "Break").Code);
        }, commit: false);
    }

    [Fact]
    public async Task WorkforceStep_ReportsAWorkerWhoseTeamDoesNotExist()
    {
        // Arrange
        await using var harness = await WorkforceTests.CreateAsync();
        var step = JsonNode.Parse("""
            {
              "name": "Workforce",
              "Workers": [ { "displayName": "Lost", "teamMemberships": [ { "teamName": "Nowhere" } ] } ]
            }
            """).AsObject();

        // Act
        var errors = await RunAsync(harness, step);

        // Assert
        Assert.Single(errors);
    }

    [Fact]
    public async Task WorkforceStep_ReadsSchedulingValuesFromPropertiesAndTheOlderWorkerMembers()
    {
        // Arrange
        await using var harness = await WorkforceTests.CreateAsync();
        var step = JsonNode.Parse("""
            {
              "name": "Workforce",
              "Workers": [
                { "itemId": "lead0000000000000000000000", "displayName": "Lead", "employeeNumber": "E1",
                  "properties": { "WorkforceStaffSettings": { "minHoursPerWeek": 10, "maxHoursPerDay": 9,
                    "availability": [ { "day": "Monday", "start": "08:00:00", "end": "12:00:00", "preference": "Preferred" } ] } } },
                { "displayName": "Older", "employeeNumber": "E2", "managerWorkerId": "lead0000000000000000000000",
                  "minHoursPerWeek": 20, "maxHoursPerWeek": 30,
                  "availability": [ { "day": "Friday", "start": "09:00:00", "end": "17:00:00", "preference": "Unavailable" } ] }
              ]
            }
            """).AsObject();

        // Act
        var errors = await RunAsync(harness, step);

        // Assert
        Assert.Empty(errors);

        await harness.RunAsync(async services =>
        {
            var manager = services.GetRequiredService<IStaffMemberManager>();
            var lead = await manager.FindByEmployeeNumberAsync("E1");
            var older = await manager.FindByEmployeeNumberAsync("E2");

            Assert.Equal(10m, lead.MinHoursPerWeek);
            Assert.Equal(9m, lead.MaxHoursPerDay);
            var leadWindow = Assert.Single(lead.Availability);
            Assert.Equal(DayOfWeek.Monday, leadWindow.Day);
            Assert.Equal(AvailabilityPreference.Preferred, leadWindow.Preference);

            Assert.Equal(lead.ItemId, older.ManagerId);
            Assert.Equal(20m, older.MinHoursPerWeek);
            Assert.Equal(30m, older.MaxHoursPerWeek);
            var olderWindow = Assert.Single(older.Availability);
            Assert.Equal(DayOfWeek.Friday, olderWindow.Day);
            Assert.Equal(AvailabilityPreference.Unavailable, olderWindow.Preference);
        }, commit: false);
    }

    [Theory]
    [InlineData("location", "address")]
    [InlineData("Location", "Address")]
    public async Task WorkforceStep_MovesTheOlderLocationAddressToTheTeamAddress_InAnyCase(string locationName, string addressName)
    {
        // Arrange
        await using var harness = await WorkforceTests.CreateAsync();
        var step = JsonNode.Parse($$"""
            {
              "name": "Workforce",
              "Teams": [ { "name": "Riverside", "kind": "Site", "{{locationName}}": { "{{addressName}}": " 100 River Road " } } ]
            }
            """).AsObject();

        // Act
        var errors = await RunAsync(harness, step);

        // Assert
        Assert.Empty(errors);

        await harness.RunAsync(async services =>
        {
            var team = (await services.GetRequiredService<ITeamManager>().GetAllAsync()).Single(item => item.Name == "Riverside");

            Assert.Equal("100 River Road", team.Address?.AddressLine1);
        }, commit: false);
    }

    private static Task<IList<string>> RunAsync(CalendarTestHarness harness, JsonObject step)
    {
        return harness.RunAsync(async services =>
        {
            var context = new RecipeExecutionContext { Name = WorkforceConstants.RecipeStepName, Step = step.DeepClone().AsObject() };

            await ActivatorUtilities.CreateInstance<WorkforceRecipeStep>(services).ExecuteAsync(context);

            return context.Errors;
        });
    }
}
