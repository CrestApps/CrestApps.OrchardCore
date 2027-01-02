using System.Runtime.CompilerServices;
using CrestApps.OrchardCore.BusinessHours;
using CrestApps.OrchardCore.BusinessHours.Models;
using CrestApps.OrchardCore.Calendars;
using CrestApps.OrchardCore.Consent;
using CrestApps.OrchardCore.OutboundRules.Core.Facts;
using CrestApps.OrchardCore.OutboundRules.Core.Services;
using CrestApps.OrchardCore.OutboundRules.Data;
using CrestApps.OrchardCore.OutboundRules.Data.Parameters;
using CrestApps.OrchardCore.OutboundRules.Facts;
using CrestApps.OrchardCore.OutboundRules.Models;
using CrestApps.OrchardCore.OutboundRules.Rules;

namespace CrestApps.OrchardCore.OutboundRules.Core.Rules;

/// <summary>
/// Keeps the hours, days and legal holidays of every place the person can be in, and the hours the site set for itself.
/// When it is closed, the result says the first second at which every one of them is open.
/// </summary>
public sealed class CallingHoursRule : IOutboundRule
{
    // Longer than a permit lives: an end that is further away can't matter to it.
    private static readonly TimeSpan _lookAhead = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan _horizon = TimeSpan.FromDays(45);

    private static readonly string[] _purposesWithoutOwnHours =
    [
        ConsentPurposes.SecurityCode,
        ConsentPurposes.ComplianceReply,
        ConsentPurposes.ServiceTransfer,
        ConsentPurposes.ConversationReply,
        ConsentPurposes.RequestedCallback,
    ];

    // The schedule of a version never changes, and building one reads a few hundred dates.
    private readonly ConditionalWeakTable<OutboundRuleVersion, HoursSchedule> _schedules = [];

    /// <inheritdoc/>
    public string Name => "own-hours";

    /// <inheritdoc/>
    public string Family => OutboundRuleFamilies.Hours;

    /// <inheritdoc/>
    public IReadOnlyCollection<string> FactKeys { get; } =
    [
        OutboundFactKeys.Location,
        OutboundFactKeys.ConsentGrants,
        OutboundFactKeys.OwnHours,
    ];

    /// <inheritdoc/>
    public IEnumerable<OutboundRuleResult> Evaluate(OutboundRuleContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        var results = new List<OutboundRuleResult>();
        var constraints = new List<Constraint>();

        AddLegalHours(context, results, constraints);
        AddOwnHours(context, results, constraints);

        var closed = constraints.Where(constraint => !constraint.IsOpen(context.NowUtc)).ToList();
        var opensUtc = closed.Count == 0 ? null : FindOpening(constraints, context.NowUtc);

        foreach (var constraint in constraints)
        {
            if (!closed.Contains(constraint))
            {
                results.Add(constraint.Result with
                {
                    ValidUntilUtc = constraint.GetClosing(context.NowUtc, _lookAhead),
                });

                continue;
            }

            var reason = constraint.IsOwn
                ? OutboundReasonCodes.OutsideOwnHours
                : constraint.IsClosedAllDay(context.NowUtc) ? OutboundReasonCodes.ClosedDay : OutboundReasonCodes.OutsideHours;

            results.Add(constraint.Result with
            {
                Outcome = opensUtc is null ? OutboundOutcome.Refused : OutboundOutcome.NotBefore,
                NotBeforeUtc = opensUtc,
                ReasonCode = reason,
            });
        }

        return results;
    }

    private void AddLegalHours(OutboundRuleContext context, List<OutboundRuleResult> results, List<Constraint> constraints)
    {
        var grants = context.Facts.Get(OutboundFactKeys.ConsentGrants).As<ConsentGrantsFact>()?.Grants;

        foreach (var applicable in context.GetRules(OutboundRuleFamilies.Hours))
        {
            var parameters = applicable.Version.GetParameters<HoursParameters>();
            var waiver = ConsentMatcher.FindWaiver(parameters.WaivedBy, grants, context.Request, context.NowUtc);

            if (waiver is not null)
            {
                results.Add(this.Pass(waiver.GrantId).For(applicable));

                continue;
            }

            var jurisdiction = context.RuleSet.GetJurisdiction(applicable.Definition.Jurisdiction);

            // A place that proclaims its holidays has to be looked up again each year.
            if (parameters.ClosedOnHolidays &&
                context.IsAutomated &&
                jurisdiction?.HolidaysKnownUntil is DateOnly knownUntil &&
                applicable.Places.Any(place => context.GetDay(place.TimeZoneId) > knownUntil))
            {
                results.Add(this.Refuse(OutboundReasonCodes.RuleExpired, applicable.Definition.Id).For(applicable) with
                {
                    Overridable = false,
                });

                continue;
            }

            var schedule = _schedules.GetValue(applicable.Version, version => CreateSchedule(version, parameters, jurisdiction));

            constraints.Add(new Constraint(
                this.Pass().For(applicable),
                schedule,
                applicable.Places.Select(place => place.TimeZoneId).Distinct(StringComparer.Ordinal).ToArray(),
                IsOwn: false));
        }
    }

    private void AddOwnHours(OutboundRuleContext context, List<OutboundRuleResult> results, List<Constraint> constraints)
    {
        // Somebody who needs a code, or who is talking with us, isn't told to come back in the morning.
        if (_purposesWithoutOwnHours.Contains(context.Request.Purpose, StringComparer.OrdinalIgnoreCase))
        {
            return;
        }

        var fact = context.Facts.Get(OutboundFactKeys.OwnHours);

        if (fact.State == OutboundFactState.Unavailable)
        {
            results.Add(this.Wait(context.RetryUtc, OutboundReasonCodes.EvidenceUnavailable, OutboundFactKeys.OwnHours));

            return;
        }

        foreach (var own in fact.As<OwnHoursFact>()?.Schedules ?? [])
        {
            var timeZoneIds = own.AtPersonsPlace
                ? context.Places.Select(place => place.TimeZoneId).Distinct(StringComparer.Ordinal).ToArray()
                : [];

            constraints.Add(new Constraint(
                this.Pass(own.Name),
                own.Schedule,
                timeZoneIds.Length == 0 ? [own.Schedule.TimeZoneId] : timeZoneIds,
                IsOwn: true));
        }
    }

    private static HoursSchedule CreateSchedule(OutboundRuleVersion version, HoursParameters parameters, OutboundJurisdiction jurisdiction)
    {
        var schedule = new HoursSchedule();

        foreach (var window in parameters.Windows)
        {
            foreach (var day in window.Days)
            {
                schedule.Windows.Add(new HoursWindow
                {
                    Day = day,
                    OpenMinute = (int)window.Opens.ToTimeSpan().TotalMinutes,
                    CloseMinute = (int)window.Closes.ToTimeSpan().TotalMinutes,
                });
            }
        }

        if (parameters.ClosedOnHolidays && jurisdiction is not null)
        {
            // Decisions are judged again for as long as they are kept, and campaigns are planned a while ahead.
            var fromYear = version.EffectiveFrom.Year < 2020 ? 2020 : version.EffectiveFrom.Year;
            schedule.DateExceptions = [.. OutboundHolidayCalendar.GetClosedDates(jurisdiction.Holidays, fromYear, fromYear + 30)];
        }

        return schedule;
    }

    private static DateTime? FindOpening(List<Constraint> constraints, DateTime nowUtc)
    {
        // A few days at a time: nearly every contact can be made the next day.
        for (var from = nowUtc; from - nowUtc < _horizon; from = from.AddDays(3))
        {
            var to = from.AddDays(3);
            IReadOnlyList<TimeWindow> open = [new TimeWindow(from, to)];

            foreach (var constraint in constraints)
            {
                open = constraint.Narrow(open, from, to);

                if (open.Count == 0)
                {
                    break;
                }
            }

            if (open.Count > 0)
            {
                return open[0].StartUtc;
            }
        }

        return null;
    }

    private sealed record Constraint(
        OutboundRuleResult Result,
        HoursSchedule Schedule,
        string[] TimeZoneIds,
        bool IsOwn)
    {
        public bool IsOpen(DateTime nowUtc)
            => TimeZoneIds.All(timeZoneId => HoursScheduleEvaluator.IsOpen(Schedule, nowUtc, timeZoneId));

        public bool IsClosedAllDay(DateTime nowUtc)
            => TimeZoneIds.Any(timeZoneId => !HoursScheduleEvaluator
                .GetDayStretches(Schedule, DateOnly.FromDateTime(CalendarTime.ToLocal(nowUtc, timeZoneId)))
                .Any());

        public DateTime? GetClosing(DateTime nowUtc, TimeSpan within)
        {
            DateTime? closing = null;
            var end = nowUtc + within;

            foreach (var timeZoneId in TimeZoneIds)
            {
                var windows = HoursScheduleEvaluator.GetOpenWindows(Schedule, nowUtc, end, timeZoneId);

                if (windows.Count > 0 && windows[0].EndUtc < end && (closing is null || windows[0].EndUtc < closing))
                {
                    closing = windows[0].EndUtc;
                }
            }

            return closing;
        }

        public IReadOnlyList<TimeWindow> Narrow(IReadOnlyList<TimeWindow> open, DateTime fromUtc, DateTime toUtc)
        {
            foreach (var timeZoneId in TimeZoneIds)
            {
                var windows = HoursScheduleEvaluator.GetOpenWindows(Schedule, fromUtc, toUtc, timeZoneId);

                open = open
                    .SelectMany(window => windows.Select(other => window.Intersect(other)))
                    .Where(window => window is { IsEmpty: false })
                    .Select(window => window.Value)
                    .OrderBy(window => window.StartUtc)
                    .ToArray();
            }

            return open;
        }
    }
}
