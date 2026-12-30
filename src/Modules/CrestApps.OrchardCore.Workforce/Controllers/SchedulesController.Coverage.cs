using System.Globalization;
using CrestApps.Core;
using CrestApps.OrchardCore.Calendars;
using CrestApps.OrchardCore.Calendars.Models;
using CrestApps.OrchardCore.Calendars.Services;
using CrestApps.OrchardCore.Staff.Models;
using CrestApps.OrchardCore.Staff.Services;
using CrestApps.OrchardCore.Teams.Models;
using CrestApps.OrchardCore.Teams.Services;
using CrestApps.OrchardCore.Workforce.Core.Services;
using CrestApps.OrchardCore.Workforce.Models;
using CrestApps.OrchardCore.Workforce.Services;
using CrestApps.OrchardCore.Workforce.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Localization;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Options;
using OrchardCore.Admin;
using OrchardCore.DisplayManagement;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.ModelBinding;
using OrchardCore.DisplayManagement.Notify;
using OrchardCore.Modules;
using OrchardCore.Navigation;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.Workforce.Controllers;

// The board's coverage: for each day, how often and how far the schedule falls short of the team's requirement.
public sealed partial class SchedulesController
{
    private async Task AddCoverageAsync(ScheduleBoardViewModel model, SchedulePeriod period, Team team)
    {
        if (model.Days.Count == 0)
        {
            return;
        }

        var timeZoneId = await TimeZoneOfAsync(team);
        var intervals = await _coverageService.ComputeAsync(new CoverageQuery
        {
            TeamId = team.ItemId,
            From = model.Days[0],
            To = model.Days[^1],
            IntervalMinutes = CoverageIntervalMinutes,
            ScenarioId = period.PrimaryScenarioId,
        }, HttpContext.RequestAborted);

        foreach (var day in model.Days)
        {
            model.Coverage[day] = new ScheduleDayCoverageViewModel();
        }

        foreach (var interval in intervals.Where(interval => interval.Target > 0 || interval.Minimum > 0))
        {
            var local = CalendarTime.ToLocal(interval.StartUtc, timeZoneId);
            var day = DateOnly.FromDateTime(local);

            if (!model.Coverage.TryGetValue(day, out var coverage))
            {
                continue;
            }

            coverage.HasRequirement = true;

            if (interval.Scheduled < interval.Minimum)
            {
                coverage.ShortIntervals++;

                if (interval.Minimum - interval.Scheduled > coverage.WorstShort)
                {
                    coverage.WorstShort = interval.Minimum - interval.Scheduled;
                    coverage.WorstShortAt = TimeOnly.FromDateTime(local);
                }
            }

            if (interval.Gap > 0)
            {
                coverage.UnderTargetIntervals++;
            }

            if (interval.Gap > coverage.WorstGap)
            {
                coverage.WorstGap = interval.Gap;
                coverage.WorstAt = TimeOnly.FromDateTime(local);
            }
        }
    }
}
