using System.ComponentModel.DataAnnotations;
using CrestApps.Core.Handlers;
using CrestApps.Core.Models;
using CrestApps.OrchardCore.Core.Handlers;
using CrestApps.OrchardCore.ResourcePlanning.Models;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.ResourcePlanning.Core.Services;

/// <summary>
/// Stamps capacity profiles and checks their rules, for the editor, recipes and the services alike: one profile per
/// staff member, a contract of minutes per day or per week on at least one work day, a shift pattern whose shifts have
/// a length and a break shorter than it, and a utilization target between 0 and 200 percent.
/// </summary>
internal sealed class CapacityProfileHandler : AuditedCatalogEntryHandlerBase<CapacityProfile>
{
    private readonly CapacityProfileStore _store;

    internal readonly IStringLocalizer S;

    public CapacityProfileHandler(CapacityProfileStore store, IHttpContextAccessor httpContextAccessor, IClock clock, IStringLocalizer<CapacityProfileHandler> stringLocalizer)
        : base(httpContextAccessor, clock)
    {
        _store = store;
        S = stringLocalizer;
    }

    public override async Task ValidatingAsync(ValidatingContext<CapacityProfile> context, CancellationToken cancellationToken = default)
    {
        var profile = context.Model;

        profile.WorkDays = [.. (profile.WorkDays ?? []).Distinct().OrderBy(day => ((int)day + 6) % 7)];
        profile.Shifts ??= [];

        if (string.IsNullOrEmpty(profile.StaffMemberId))
        {
            context.Result.Fail(new ValidationResult(S["Choose a staff member."], [nameof(CapacityProfile.StaffMemberId)]));
        }
        else if (await _store.FindByStaffMemberAsync(profile.StaffMemberId, cancellationToken) is { } other && other.ItemId != profile.ItemId)
        {
            context.Result.Fail(new ValidationResult(S["This person already has a capacity profile."], [nameof(CapacityProfile.StaffMemberId)]));
        }

        if (profile.MinutesPerDay < 0 || profile.WeeklyMinutes < 0)
        {
            context.Result.Fail(new ValidationResult(S["Contracted minutes can't be negative."], [nameof(CapacityProfile.MinutesPerDay)]));
        }

        if (profile.MinutesPerDay > 24 * 60)
        {
            context.Result.Fail(new ValidationResult(S["A work day has at most 24 hours."], [nameof(CapacityProfile.MinutesPerDay)]));
        }

        if (profile.Source == CapacitySourceKind.Contract)
        {
            if (profile.MinutesPerDay.HasValue == profile.WeeklyMinutes.HasValue)
            {
                context.Result.Fail(new ValidationResult(S["A contract gives either the hours of a work day or the hours of a week."], [nameof(CapacityProfile.MinutesPerDay)]));
            }

            if (profile.WorkDays.Count == 0)
            {
                context.Result.Fail(new ValidationResult(S["Choose the days of the week the contract works."], [nameof(CapacityProfile.WorkDays)]));
            }
        }

        if (profile.Source == CapacitySourceKind.ShiftPattern)
        {
            if (profile.Shifts.Count == 0)
            {
                context.Result.Fail(new ValidationResult(S["A shift pattern needs at least one shift."], [nameof(CapacityProfile.Shifts)]));
            }

            foreach (var shift in profile.Shifts)
            {
                var minutes = shift.End > shift.Start ? (shift.End - shift.Start).TotalMinutes : (TimeSpan.FromDays(1) - (shift.Start - shift.End)).TotalMinutes;

                if (shift.End == shift.Start || shift.Days.Count == 0 || shift.BreakMinutes < 0 || shift.BreakMinutes >= minutes)
                {
                    context.Result.Fail(new ValidationResult(S["Each shift needs days, an end that differs from its start and a break shorter than the shift."], [nameof(CapacityProfile.Shifts)]));

                    break;
                }
            }
        }

        if (profile.UtilizationTargetPercent is < 0 or > 200)
        {
            context.Result.Fail(new ValidationResult(S["The utilization target is between 0 and 200 percent."], [nameof(CapacityProfile.UtilizationTargetPercent)]));
        }
    }
}
