using CrestApps.OrchardCore.ResourcePlanning.Models;
using CrestApps.OrchardCore.ResourcePlanning.ViewModels;
using CrestApps.OrchardCore.Staff.Services;
using Microsoft.Extensions.Localization;
using OrchardCore;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Shapes;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.ResourcePlanning.Drivers;

/// <summary>
/// Shows a capacity profile in the list (List and Grid layouts), and its editor in three cards: the person, their
/// working time, and their holidays and utilization target.
/// </summary>
internal sealed class CapacityProfileDisplayDriver : DisplayDriver<CapacityProfile>
{
    private static readonly LocalizationSource _personSource = LocalizationSource.Create<CapacityProfileDisplayDriver>("Person");
    private static readonly LocalizationSource _workingTimeSource = LocalizationSource.Create<CapacityProfileDisplayDriver>("Working time");
    private static readonly LocalizationSource _holidaysAndTargetSource = LocalizationSource.Create<CapacityProfileDisplayDriver>("Holidays and target");

    private readonly IStaffDirectory _staff;

    internal readonly IStringLocalizer S;

    public CapacityProfileDisplayDriver(IStaffDirectory staff, IStringLocalizer<CapacityProfileDisplayDriver> stringLocalizer)
    {
        _staff = staff;
        S = stringLocalizer;
    }

    public override async Task<IDisplayResult> DisplayAsync(CapacityProfile profile, BuildDisplayContext context)
    {
        if (context.DisplayType is not (OrchardCoreConstants.DisplayType.SummaryAdmin or OrchardCoreConstants.DisplayType.SummaryAdminGrid))
        {
            return null;
        }

        var name = (await _staff.GetNamesAsync([profile.StaffMemberId])).GetValueOrDefault(profile.StaffMemberId ?? string.Empty) ?? profile.StaffMemberId;

        if (context.Shape is Shape rowShape)
        {
            rowShape.Classes.Add("item");
            rowShape.Attributes["data-filter-value"] = (name ?? string.Empty).ToLowerInvariant();
        }

        return Combine(
            View("CapacityProfile_Fields_SummaryAdmin", new CapacityProfileRowViewModel(profile, name))
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Content:1")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Name:1"),
            View("CapacityProfile_Tags_SummaryAdmin", new CapacityProfileRowViewModel(profile, name))
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Tags:5")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Details:5"),
            View("CapacityProfile_Buttons_SummaryAdmin", new CapacityProfileRowViewModel(profile, name)).Location("Actions:5"),
            View("CapacityProfile_ActionsMenu_SummaryAdmin", new CapacityProfileRowViewModel(profile, name)).Location("ActionsMenu:10"));
    }

    public override IDisplayResult Edit(CapacityProfile profile, BuildEditorContext context)
        => Combine(
            Initialize<CapacityProfilePersonViewModel>("CapacityProfilePerson_Edit", model => model.StaffMemberId = profile.StaffMemberId)
                .Location(l => l.Zone("Content", "1").Card(_personSource, "10")),
            Initialize<CapacityProfileWorkingTimeViewModel>("CapacityProfileWorkingTime_Edit", async model =>
            {
                model.Source = profile.Source;
                model.ByDay = !profile.WeeklyMinutes.HasValue;
                model.HoursPerDay = Hours(profile.MinutesPerDay);
                model.HoursPerWeek = Hours(profile.WeeklyMinutes);
                model.WorkDays = [.. profile.WorkDays];
                model.Shifts = [.. profile.Shifts.Select(shift => new CapacityShiftRowViewModel { Days = [.. shift.Days], Start = shift.Start, End = shift.End, BreakMinutes = shift.BreakMinutes })];

                if (!string.IsNullOrEmpty(profile.StaffMemberId) && (await _staff.GetAsync([profile.StaffMemberId])).TryGetValue(profile.StaffMemberId, out var member))
                {
                    model.StaffContractedHours = member.ContractedHoursPerWeek;
                }
            }).Location(l => l.Zone("Content", "1").Card(_workingTimeSource, "20")),
            Initialize<CapacityProfileTargetsViewModel>("CapacityProfileTargets_Edit", model =>
            {
                model.HolidayScheduleId = profile.HolidayScheduleId;
                model.UtilizationTargetPercent = profile.UtilizationTargetPercent;
            }).Location(l => l.Zone("Content", "1").Card(_holidaysAndTargetSource, "30")));

    public override async Task<IDisplayResult> UpdateAsync(CapacityProfile profile, UpdateEditorContext context)
    {
        var person = new CapacityProfilePersonViewModel();
        var time = new CapacityProfileWorkingTimeViewModel();
        var targets = new CapacityProfileTargetsViewModel();

        await context.Updater.TryUpdateModelAsync(person, Prefix);
        await context.Updater.TryUpdateModelAsync(time, Prefix);
        await context.Updater.TryUpdateModelAsync(targets, Prefix);

        profile.StaffMemberId = string.IsNullOrWhiteSpace(person.StaffMemberId) ? null : person.StaffMemberId.Trim();
        profile.Source = time.Source;
        profile.MinutesPerDay = time.ByDay ? Minutes(time.HoursPerDay) : null;
        profile.WeeklyMinutes = time.ByDay ? null : Minutes(time.HoursPerWeek);
        profile.WorkDays = [.. (time.WorkDays ?? []).Distinct()];
        profile.Shifts = [.. (time.Shifts ?? [])
            .Where(row => row.Start.HasValue && row.End.HasValue && row.Days is { Count: > 0 })
            .Select(row => new CapacityShiftPattern { Days = [.. row.Days.Distinct()], Start = row.Start.Value, End = row.End.Value, BreakMinutes = row.BreakMinutes })];
        profile.HolidayScheduleId = string.IsNullOrEmpty(targets.HolidayScheduleId) ? null : targets.HolidayScheduleId;
        profile.UtilizationTargetPercent = targets.UtilizationTargetPercent;

        return Edit(profile, context);
    }

    internal static decimal? Hours(int? minutes)
        => minutes is { } value ? Math.Round(value / 60m, 2) : null;

    internal static int? Minutes(decimal? hours)
        => hours is { } value ? (int)Math.Round(value * 60, MidpointRounding.AwayFromZero) : null;
}

/// <summary>
/// A capacity profile in the list, with its person's name.
/// </summary>
/// <param name="Profile">The profile.</param>
/// <param name="Name">The person's name.</param>
public sealed record CapacityProfileRowViewModel(CapacityProfile Profile, string Name);
