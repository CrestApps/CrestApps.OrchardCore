using CrestApps.Core;
using CrestApps.OrchardCore.Calendars;
using CrestApps.OrchardCore.Calendars.Models;
using CrestApps.OrchardCore.Teams.Services;
using CrestApps.OrchardCore.Workforce.Core.Services;
using CrestApps.OrchardCore.Workforce.Models;
using Microsoft.Extensions.DependencyInjection;
using static CrestApps.OrchardCore.Workforce.Core.Services.WorkforceSetting;

namespace CrestApps.OrchardCore.Workforce;

internal sealed class WorkforceSettingUsage : IWorkforceSettingUsage
{
    public async Task<bool> IsUsedAsync(IServiceProvider services, string kind, string id, CancellationToken token)
        => kind switch
        {
            "activityCode" =>
                await AnyAsync<ShiftTemplate>(services, t => t.Segments.Any(s => s.ActivityCodeId == id), token) ||
                await AnyAsync<DraftShift>(services, t => t.Segments.Any(s => s.ActivityCodeId == id), token) ||
                await AnyAsync<TimePunch>(services, p => p.ActivityCodeId == id, token) ||
                await AnyAsync<Timesheet>(services, t => t.Lines.Any(l => l.ActivityCodeId == id), token) ||
                await AnyAsync<CalendarEvent>(services, e => e.TryGet<ShiftData>(out var shift) &&
                    shift.Segments.Any(segment => segment.ActivityCodeId == id), token, CalendarsConstants.CollectionName),
            "shiftTemplate" =>
                await AnyAsync<ShiftPattern>(services, p => p.Days.Any(d => d.TemplateId == id), token) ||
                await AnyAsync<DraftShift>(services, d => d.TemplateId == id, token) ||
                await AnyAsync<OpenShift>(services, o => o.TemplateId == id, token) ||
                await AnyAsync<CalendarEvent>(services, e => e.TryGet<ShiftData>(out var shift) &&
                    shift.ShiftTemplateId == id, token, CalendarsConstants.CollectionName),
            "laborRuleSet" =>
                await AnyAsync<LaborRuleOverride>(services, o => o.RuleSetId == id, token) ||
                await AnyAsync<PredictabilityPayEntry>(services, p => p.RuleSetId == id, token),
            "timeOffType" =>
                await AnyAsync<TimeOffPolicy>(services, p => p.TypeId == id, token) ||
                await AnyAsync<TimeOffAllotment>(services, a => a.TypeIds.Contains(id), token) ||
                await AnyAsync<BlackoutPeriod>(services, b => b.TypeIds.Contains(id), token) ||
                await AnyAsync<TimeOffRequest>(services, r => r.TypeId == id, token),
            "timeOffPolicy" =>
                await AnyAsync<TimeOffRequest>(services, r => r.PolicyId == id, token) ||
                await AnyAsync<TimeOffLedgerEntry>(services, e => e.PolicyId == id, token),
            "timeClockPolicy" => (await services.GetRequiredService<ITeamManager>().GetAllAsync(token))
                .Any(t => t.TryGet<WorkforceTeamSettings>(out var settings) && settings.TimeClockPolicyId == id),
            _ => false,
        };
}
