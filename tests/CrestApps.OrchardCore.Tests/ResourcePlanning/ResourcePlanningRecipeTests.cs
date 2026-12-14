using CrestApps.Core.Services;
using CrestApps.OrchardCore.Projects;
using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.ResourcePlanning.Core.Services;
using CrestApps.OrchardCore.ResourcePlanning.Deployments;
using CrestApps.OrchardCore.ResourcePlanning.Models;
using CrestApps.OrchardCore.ResourcePlanning.Recipes;
using CrestApps.OrchardCore.Tests.Doubles;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Tests.ResourcePlanning;

/// <summary>
/// The Resource Planning recipe and deployment steps (WP10-T02 and T03, recipe R6): exporting capacity profiles and
/// allocations and importing them into another site gives the same records.
/// </summary>
public sealed class ResourcePlanningRecipeTests
{
    [Fact]
    public async Task ExportThenImport_SameProfilesAndAllocations()
    {
        // Arrange: a profile with a shift pattern, a confirmed allocation of a task and a released one of a role.
        await using var source = await ResourcePlanningKit.CreateAsync();
        await source.RunAsync(async services =>
        {
            var profiles = services.GetRequiredService<ICatalogManager<CapacityProfile>>();
            var profile = await profiles.NewAsync();

            profile.StaffMemberId = "ana";
            profile.Source = CapacitySourceKind.ShiftPattern;
            profile.Shifts = [new CapacityShiftPattern { Days = [DayOfWeek.Monday, DayOfWeek.Tuesday], Start = new TimeOnly(22, 0), End = new TimeOnly(6, 0), BreakMinutes = 30 }];
            profile.HolidayScheduleId = "holidays";
            profile.UtilizationTargetPercent = 75;
            await profiles.CreateAsync(profile);

            var allocations = services.GetRequiredService<ICatalogManager<Allocation>>();
            var task = await allocations.NewAsync();

            task.StaffMemberId = "ana";
            task.WorkItem = new RecordRef(ProjectsConstants.RecordKinds.ProjectTask, "task-1");
            task.StartDate = new DateOnly(2026, 12, 7);
            task.EndDate = new DateOnly(2026, 12, 11);
            task.MinutesPerDay = 240;
            task.Kind = AllocationKind.Hard;
            task.OverrideReason = "Cover.";
            task.IdempotencyKey = "ProjectTask:task-1:ana";
            await allocations.CreateAsync(task);

            var role = await allocations.NewAsync();

            role.WorkRoleId = "engineer";
            role.StartDate = new DateOnly(2026, 12, 14);
            role.EndDate = new DateOnly(2026, 12, 18);
            role.TotalMinutes = 1000;
            role.Status = AllocationStatus.Released;
            await allocations.CreateAsync(role);
        });

        // Act
        var profilesStep = await source.RunAsync(services => RecipeRoundTrip.ExportAsync(new CapacityProfilesDeploymentSource(services.GetRequiredService<ICatalogManager<CapacityProfile>>()), new CapacityProfilesDeploymentStep()));
        var allocationsStep = await source.RunAsync(services => RecipeRoundTrip.ExportAsync(new AllocationsDeploymentSource(services.GetRequiredService<ICatalogManager<Allocation>>()), new AllocationsDeploymentStep()));

        await using var target = await ResourcePlanningKit.CreateAsync();
        var profileErrors = await target.RunAsync(services => RecipeRoundTrip.RunAsync(new CapacityProfilesRecipeStep(services.GetRequiredService<ICatalogManager<CapacityProfile>>(), services.GetRequiredService<CapacityProfileStore>()), profilesStep));
        var allocationErrors = await target.RunAsync(services => RecipeRoundTrip.RunAsync(new AllocationsRecipeStep(services.GetRequiredService<ICatalogManager<Allocation>>(), services.GetRequiredService<AllocationStore>()), allocationsStep));
        var (sourceProfiles, sourceAllocations) = await ReadAsync(source);
        var (targetProfiles, targetAllocations) = await ReadAsync(target);

        // Assert
        Assert.Empty(profileErrors);
        Assert.Empty(allocationErrors);
        Assert.Equal(sourceProfiles.Select(Profile), targetProfiles.Select(Profile));
        Assert.Equal(sourceAllocations.Select(Allocation), targetAllocations.Select(Allocation));
    }

    [Theory]
    [InlineData(null, "2026-12-11", "StartDate")]
    [InlineData("2026-12-07", null, "EndDate")]
    public async Task AnAllocationWithoutItsFirstOrLastDay_IsRefused_FromARecipeAsFromTheEditor(string start, string end, string member)
    {
        // Arrange: the editor leaves a day it wasn't given unset, so the allocation's rules ask for it.
        await using var kit = await ResourcePlanningKit.CreateAsync();

        // Act
        var result = await kit.RunAsync(async services =>
        {
            var allocations = services.GetRequiredService<ICatalogManager<Allocation>>();
            var allocation = await allocations.NewAsync();

            allocation.StaffMemberId = "ana";
            allocation.StartDate = start is null ? default : DateOnly.Parse(start, System.Globalization.CultureInfo.InvariantCulture);
            allocation.EndDate = end is null ? default : DateOnly.Parse(end, System.Globalization.CultureInfo.InvariantCulture);
            allocation.MinutesPerDay = 60;

            return await allocations.ValidateAsync(allocation);
        });

        // Assert
        Assert.False(result.Succeeded);
        Assert.Contains(result.Errors, error => error.MemberNames.Contains(member));
    }

    private static Task<(IReadOnlyList<CapacityProfile> Profiles, IReadOnlyList<Allocation> Allocations)> ReadAsync(ResourcePlanningKit kit)
        => kit.RunAsync<(IReadOnlyList<CapacityProfile>, IReadOnlyList<Allocation>)>(async services => (
            [.. (await services.GetRequiredService<ICatalogManager<CapacityProfile>>().GetAllAsync()).OrderBy(profile => profile.ItemId, StringComparer.Ordinal)],
            [.. (await services.GetRequiredService<ICatalogManager<Allocation>>().GetAllAsync()).OrderBy(allocation => allocation.ItemId, StringComparer.Ordinal)]));

    private static string Profile(CapacityProfile profile)
        => $"{profile.ItemId}|{profile.StaffMemberId}|{profile.Source}|{profile.MinutesPerDay}|{profile.WeeklyMinutes}|{string.Join(",", profile.WorkDays)}|"
            + $"{string.Join(";", profile.Shifts.Select(shift => $"{string.Join(",", shift.Days)}@{shift.Start:HH\\:mm}-{shift.End:HH\\:mm}-{shift.BreakMinutes}"))}|{profile.HolidayScheduleId}|{profile.UtilizationTargetPercent}";

    private static string Allocation(Allocation allocation)
        => $"{allocation.ItemId}|{allocation.WorkItem}|{allocation.StaffMemberId}|{allocation.WorkRoleId}|{allocation.StartDate:yyyy-MM-dd}|{allocation.EndDate:yyyy-MM-dd}|"
            + $"{allocation.MinutesPerDay}|{allocation.TotalMinutes}|{allocation.Kind}|{allocation.Status}|{allocation.OverrideReason}|{allocation.IdempotencyKey}";
}
