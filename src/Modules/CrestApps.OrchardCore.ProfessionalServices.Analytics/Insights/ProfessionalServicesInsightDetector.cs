using CrestApps.OrchardCore.Calendars;
using CrestApps.OrchardCore.ProfessionalServices.Analytics.Kpis;

namespace CrestApps.OrchardCore.ProfessionalServices.Analytics.Insights;

/// <summary>
/// Finds the insights in the site's records, with no AI: a pure engine over <see cref="ProfessionalServicesKpiData"/>, so the same records
/// always give the same cards.
/// <list type="bullet">
/// <item><b>Ticket volume:</b> the tickets created in the latest <see cref="ProfessionalServicesInsightSettings.VolumeWindowDays"/>
/// days, on the site, each desk and each account, against the usual volume: the mean of the
/// <see cref="ProfessionalServicesInsightSettings.VolumeBaselineWindows"/> windows of the same length before them. A spike has at least
/// <see cref="ProfessionalServicesInsightSettings.VolumeMinimumTickets"/> tickets, is more than
/// <see cref="ProfessionalServicesInsightSettings.VolumeStandardDeviations"/> standard deviations over the mean, and at least
/// <see cref="ProfessionalServicesInsightSettings.VolumeMinimumIncreasePercent"/> percent over it. It is high when the tickets doubled.
/// Nothing is compared until the records reach back over every window.</item>
/// <item><b>At-risk agreement:</b> an active agreement is at risk when an entitlement is used faster than its period
/// passes, it ends soon with no renewal, it lost money or its margin is low (as the Agreements block's
/// <c>AgreementProfitabilityService</c> computes it over <see cref="MarginPeriod"/>), its account's tickets missed
/// service level targets, or its account's tickets spiked. Each card lists every reason that holds.</item>
/// </list>
/// </summary>
public sealed class ProfessionalServicesInsightDetector
{
    // An agreement ending within this many days is high.
    private const int EndingSoonHighDays = 14;

    private readonly ProfessionalServicesKpiData _data;
    private readonly ProfessionalServicesKpiCalculator _calculator;
    private readonly TimeZoneInfo _timeZone;
    private readonly ProfessionalServicesInsightSettings _settings;

    /// <summary>
    /// Initializes a new instance of the <see cref="ProfessionalServicesInsightDetector"/> class.
    /// </summary>
    /// <param name="data">The records.</param>
    /// <param name="timeZone">The site's time zone, which decides the local day of an instant.</param>
    /// <param name="settings">The thresholds.</param>
    public ProfessionalServicesInsightDetector(ProfessionalServicesKpiData data, TimeZoneInfo timeZone, ProfessionalServicesInsightSettings settings)
    {
        ArgumentNullException.ThrowIfNull(data);
        ArgumentNullException.ThrowIfNull(timeZone);
        ArgumentNullException.ThrowIfNull(settings);

        _data = data;
        _timeZone = timeZone;
        _settings = settings.Normalized();
        _calculator = new ProfessionalServicesKpiCalculator(data, timeZone);
    }

    /// <summary>
    /// The UTC instant a local day starts.
    /// </summary>
    public static DateTime DayStartUtc(DateOnly date, TimeZoneInfo timeZone)
        => CalendarTime.ToUtc(date.ToDateTime(TimeOnly.MinValue), timeZone);

    /// <summary>
    /// The days the margin of an agreement is measured over: <see cref="ProfessionalServicesKpiData.AgreementEconomics"/> is loaded for
    /// them.
    /// </summary>
    /// <param name="settings">The thresholds.</param>
    /// <param name="asOf">The last day.</param>
    public static KpiPeriod MarginPeriod(ProfessionalServicesInsightSettings settings, DateOnly asOf)
    {
        ArgumentNullException.ThrowIfNull(settings);

        return new(asOf.AddDays(1 - settings.MarginDays), asOf);
    }

    /// <summary>
    /// The local days the latest window and the windows of the usual volume cover, the first and the last.
    /// </summary>
    /// <param name="asOf">The last day of the latest window.</param>
    /// <returns>The first day of the earliest window and the as-of day.</returns>
    public KpiPeriod VolumeRange(DateOnly asOf)
        => new(asOf.AddDays(1 - ((_settings.VolumeBaselineWindows + 1) * _settings.VolumeWindowDays)), asOf);

    /// <summary>
    /// Finds the insights at the end of a local day. They are open, with their reasons, severity and fingerprint; the
    /// caller keeps them.
    /// </summary>
    /// <param name="asOf">The last day the detection looks at.</param>
    /// <returns>The insights, the ticket volume ones first.</returns>
    public IReadOnlyList<ProfessionalServicesInsight> Detect(DateOnly asOf)
    {
        var volumes = Volumes(asOf);
        var insights = new List<ProfessionalServicesInsight>();

        foreach (var volume in volumes.Where(volume => volume.Spike is not null))
        {
            insights.Add(Insight(
                ProfessionalServicesInsightKind.TicketVolume,
                volume.SubjectKind,
                volume.SubjectId,
                volume.SubjectKind == ProfessionalServicesInsightSubjects.Desk ? volume.Name : null,
                volume.SubjectKind == ProfessionalServicesInsightSubjects.Account ? volume.SubjectId : null,
                asOf,
                [volume.Spike]));
        }

        var accountSpikes = volumes
            .Where(volume => volume.SubjectKind == ProfessionalServicesInsightSubjects.Account && volume.Spike is not null)
            .ToDictionary(volume => volume.SubjectId, volume => volume.Spike, StringComparer.Ordinal);
        var economics = _data.AgreementEconomics.ToDictionary(row => row.Agreement ?? string.Empty, StringComparer.Ordinal);
        var renewed = _data.Agreements
            .Where(agreement => !string.IsNullOrEmpty(agreement.RenewalOf))
            .Select(agreement => agreement.RenewalOf)
            .ToHashSet(StringComparer.Ordinal);
        var breaches = SlaBreaches(asOf);

        foreach (var agreement in _data.Agreements.Where(agreement => InForce(agreement, asOf)).OrderBy(agreement => agreement.Number ?? agreement.Id, StringComparer.Ordinal))
        {
            var reasons = new List<ProfessionalServicesInsightReason>();

            reasons.AddRange(Burn(agreement, asOf));

            if (Ending(agreement, asOf, renewed) is { } ending)
            {
                reasons.Add(ending);
            }

            if (Margin(economics.GetValueOrDefault(agreement.Id ?? string.Empty)) is { } margin)
            {
                reasons.Add(margin);
            }

            if (!string.IsNullOrEmpty(agreement.Account))
            {
                if (breaches.TryGetValue(agreement.Account, out var breach))
                {
                    reasons.Add(breach);
                }

                if (accountSpikes.TryGetValue(agreement.Account, out var spike))
                {
                    reasons.Add(Copy(spike, ProfessionalServicesInsightReasons.RisingTickets));
                }
            }

            if (reasons.Count == 0)
            {
                continue;
            }

            var name = string.Join(" ", new[] { agreement.Number, agreement.Name }.Where(part => !string.IsNullOrWhiteSpace(part)));

            insights.Add(Insight(ProfessionalServicesInsightKind.AtRiskAgreement, ProfessionalServicesInsightSubjects.Agreement, agreement.Id, name.Length == 0 ? null : name, agreement.Account, asOf, reasons));
        }

        return insights;
    }

    /// <summary>
    /// The fingerprint of an insight: its kind, its record, the codes of its reasons and its severity.
    /// </summary>
    public static string Fingerprint(ProfessionalServicesInsight insight)
    {
        ArgumentNullException.ThrowIfNull(insight);

        var codes = insight.Reasons.Select(reason => reason.Code).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal);

        return $"{insight.Kind}|{insight.SubjectKind}|{insight.SubjectId}|{string.Join(",", codes)}|{insight.Severity}";
    }

    private static ProfessionalServicesInsight Insight(ProfessionalServicesInsightKind kind, string subjectKind, string subjectId, string name, string accountId, DateOnly asOf, List<ProfessionalServicesInsightReason> reasons)
    {
        var insight = new ProfessionalServicesInsight
        {
            Kind = kind,
            SubjectKind = subjectKind,
            SubjectId = subjectId ?? string.Empty,
            SubjectName = name,
            AccountId = accountId,
            AsOf = asOf,
            Status = ProfessionalServicesInsightStatus.Open,
            Reasons = reasons,
            Severity = reasons.Max(reason => reason.Severity),
        };

        insight.Fingerprint = Fingerprint(insight);

        return insight;
    }

    // The ticket volume of the site, each desk and each account; a spike when the rule holds. The records must reach back
    // over every window of the usual volume: before that, nothing is compared.
    private List<Volume> Volumes(DateOnly asOf)
    {
        var range = VolumeRange(asOf);
        var windows = _settings.VolumeBaselineWindows + 1;
        var days = _settings.VolumeWindowDays;
        var tickets = _data.Tickets.Select(ticket => (Ticket: ticket, Day: _calculator.LocalDay(ticket.CreatedUtc))).ToList();

        if (tickets.Count == 0 || tickets.Min(ticket => ticket.Day) > range.Start)
        {
            return [];
        }

        var inRange = tickets.Where(ticket => range.Contains(ticket.Day)).ToList();
        var fromUtc = DayStartUtc(range.Start, _timeZone);
        var toUtc = DayStartUtc(asOf.AddDays(1), _timeZone);
        var volumes = new List<Volume>
        {
            Measure(ProfessionalServicesInsightSubjects.Site, string.Empty, null, inRange.Select(ticket => ticket.Day), null, null),
        };

        foreach (var desk in inRange.Where(ticket => !string.IsNullOrEmpty(ticket.Ticket.Desk)).GroupBy(ticket => ticket.Ticket.Desk, StringComparer.Ordinal).OrderBy(group => group.Key, StringComparer.Ordinal))
        {
            volumes.Add(Measure(ProfessionalServicesInsightSubjects.Desk, desk.Key, desk.First().Ticket.DeskName, desk.Select(ticket => ticket.Day), null, desk.Key));
        }

        foreach (var account in inRange.Where(ticket => !string.IsNullOrEmpty(ticket.Ticket.Account)).GroupBy(ticket => ticket.Ticket.Account, StringComparer.Ordinal).OrderBy(group => group.Key, StringComparer.Ordinal))
        {
            volumes.Add(Measure(ProfessionalServicesInsightSubjects.Account, account.Key, null, account.Select(ticket => ticket.Day), account.Key, null));
        }

        return volumes;

        Volume Measure(string subjectKind, string subjectId, string name, IEnumerable<DateOnly> createdDays, string accountId, string deskId)
        {
            var counts = new int[windows];

            foreach (var day in createdDays)
            {
                counts[(asOf.DayNumber - day.DayNumber) / days]++;
            }

            var current = counts[0];
            var baseline = counts.Skip(1).Select(count => (decimal)count).ToList();
            var mean = baseline.Average();
            var deviation = (decimal)Math.Sqrt((double)baseline.Sum(count => (count - mean) * (count - mean)) / baseline.Count);
            var spike = current >= _settings.VolumeMinimumTickets
                && current > mean + (_settings.VolumeStandardDeviations * deviation)
                && current >= mean * (1 + (_settings.VolumeMinimumIncreasePercent / 100m));

            return new Volume(subjectKind, subjectId, name, spike
                ? new ProfessionalServicesInsightReason
                {
                    Code = ProfessionalServicesInsightReasons.TicketSpike,
                    Severity = mean == 0 || current >= mean * 2 ? ProfessionalServicesInsightSeverity.High : ProfessionalServicesInsightSeverity.Medium,
                    Count = current,
                    Baseline = ProfessionalServicesKpiCalculator.Round(mean),
                    Percent = mean == 0 ? null : ProfessionalServicesKpiCalculator.Round(100m * (current - mean) / mean),
                    Days = days,
                    Tickets = new ProfessionalServicesInsightTicketEvidence
                    {
                        AccountId = accountId,
                        DeskId = deskId,
                        FromUtc = fromUtc,
                        ToUtc = toUtc,
                        Count = counts.Sum(),
                    },
                }
                : null);
        }
    }

    // The tickets of each account created in the latest days with a breached service level timer, running or ended, when
    // there are at least the minimum.
    private Dictionary<string, ProfessionalServicesInsightReason> SlaBreaches(DateOnly asOf)
    {
        var reasons = new Dictionary<string, ProfessionalServicesInsightReason>(StringComparer.Ordinal);

        if (_settings.SlaBreachMinimum == 0)
        {
            return reasons;
        }

        var period = new KpiPeriod(asOf.AddDays(1 - _settings.SlaBreachDays), asOf);
        var fromUtc = DayStartUtc(period.Start, _timeZone);
        var toUtc = DayStartUtc(asOf.AddDays(1), _timeZone);

        foreach (var account in _data.Tickets
            .Where(ticket => !string.IsNullOrEmpty(ticket.Account) && period.Contains(_calculator.LocalDay(ticket.CreatedUtc)))
            .GroupBy(ticket => ticket.Account, StringComparer.Ordinal))
        {
            var tickets = account.ToList();
            var breached = tickets.Count(ticket => (ticket.Timers ?? []).Any(timer => timer.Breached));

            if (breached < _settings.SlaBreachMinimum)
            {
                continue;
            }

            reasons[account.Key] = new ProfessionalServicesInsightReason
            {
                Code = ProfessionalServicesInsightReasons.SlaBreaches,
                Severity = breached >= 2 * _settings.SlaBreachMinimum ? ProfessionalServicesInsightSeverity.High : ProfessionalServicesInsightSeverity.Medium,
                Count = breached,
                Baseline = tickets.Count,
                Percent = ProfessionalServicesKpiCalculator.Percent(breached, tickets.Count),
                Days = _settings.SlaBreachDays,
                Tickets = new ProfessionalServicesInsightTicketEvidence { AccountId = account.Key, FromUtc = fromUtc, ToUtc = toUtc, Count = tickets.Count },
            };
        }

        return reasons;
    }

    // Each entitlement of the agreement used faster than its period passes: the share used is at least the minimum and
    // ahead of the share of the period gone by the lead. Unlimited entitlements and those with no period end are left out.
    private IEnumerable<ProfessionalServicesInsightReason> Burn(KpiAgreement agreement, DateOnly asOf)
    {
        foreach (var balance in _data.EntitlementBalances.Where(balance => balance.Agreement == agreement.Id))
        {
            if (string.Equals(balance.Kind, "Unlimited", StringComparison.OrdinalIgnoreCase)
                || balance.PeriodStart is not { } start
                || balance.PeriodEnd is not { } end
                || end < start
                || balance.UsedPercent is not { } used
                || balance.Allowance is not > 0)
            {
                continue;
            }

            var total = end.DayNumber - start.DayNumber + 1;
            var elapsed = Math.Clamp(asOf.DayNumber - start.DayNumber + 1, 1, total);
            var gone = 100m * elapsed / total;

            if (used < _settings.BurnMinimumUsedPercent || used - gone < _settings.BurnLeadPoints)
            {
                continue;
            }

            yield return new ProfessionalServicesInsightReason
            {
                Code = ProfessionalServicesInsightReasons.EntitlementBurn,
                Severity = used >= 100 ? ProfessionalServicesInsightSeverity.High : ProfessionalServicesInsightSeverity.Medium,
                Financial = string.Equals(balance.Kind, "Money", StringComparison.OrdinalIgnoreCase),
                Name = balance.Name,
                Percent = ProfessionalServicesKpiCalculator.Round(used),
                Baseline = ProfessionalServicesKpiCalculator.Round(gone),
                Date = ProfessionalServicesKpiCalculator.RunsOut(balance, asOf),
            };
        }
    }

    // An active agreement whose last day is within the days set, and that no agreement renews.
    private ProfessionalServicesInsightReason Ending(KpiAgreement agreement, DateOnly asOf, HashSet<string> renewed)
    {
        if (_settings.EndingWithinDays == 0 || agreement.End is not { } end || end < asOf || renewed.Contains(agreement.Id ?? string.Empty))
        {
            return null;
        }

        var left = end.DayNumber - asOf.DayNumber;

        return left > _settings.EndingWithinDays
            ? null
            : new ProfessionalServicesInsightReason
            {
                Code = ProfessionalServicesInsightReasons.EndingWithoutRenewal,
                Severity = left <= EndingSoonHighDays ? ProfessionalServicesInsightSeverity.High : ProfessionalServicesInsightSeverity.Medium,
                Date = end,
                Days = left,
            };
    }

    // A loss, or a margin under the minimum, over the latest days set; an agreement with no revenue and no cost is left out.
    private ProfessionalServicesInsightReason Margin(AgreementEconomics economics)
    {
        if (economics is null || (economics.Revenue == 0 && economics.LaborCost + economics.Expenses + economics.Parts == 0))
        {
            return null;
        }

        if (economics.Profit < 0)
        {
            return new ProfessionalServicesInsightReason
            {
                Code = ProfessionalServicesInsightReasons.NegativeMargin,
                Severity = ProfessionalServicesInsightSeverity.High,
                Financial = true,
                Amount = economics.Profit,
                Currency = _data.Currency,
                Percent = economics.MarginPercent,
                Days = _settings.MarginDays,
            };
        }

        return economics.MarginPercent is { } margin && margin < _settings.MinimumMarginPercent
            ? new ProfessionalServicesInsightReason
            {
                Code = ProfessionalServicesInsightReasons.LowMargin,
                Severity = ProfessionalServicesInsightSeverity.Medium,
                Financial = true,
                Amount = economics.Profit,
                Currency = _data.Currency,
                Percent = margin,
                Baseline = _settings.MinimumMarginPercent,
                Days = _settings.MarginDays,
            }
            : null;
    }

    // An agreement in force at the as-of day: active (or with no status, as in a fixture), started, not ended.
    private static bool InForce(KpiAgreement agreement, DateOnly asOf)
        => (agreement.Status is null || string.Equals(agreement.Status, "Active", StringComparison.Ordinal))
            && agreement.Start <= asOf
            && (agreement.CancelledOn is not { } ended || asOf < ended);

    private static ProfessionalServicesInsightReason Copy(ProfessionalServicesInsightReason reason, string code)
        => new()
        {
            Code = code,
            Severity = reason.Severity,
            Financial = reason.Financial,
            Count = reason.Count,
            Baseline = reason.Baseline,
            Percent = reason.Percent,
            Days = reason.Days,
            Tickets = reason.Tickets is { } tickets
                ? new ProfessionalServicesInsightTicketEvidence { AccountId = tickets.AccountId, DeskId = tickets.DeskId, FromUtc = tickets.FromUtc, ToUtc = tickets.ToUtc, Count = tickets.Count }
                : null,
        };

    private sealed record Volume(string SubjectKind, string SubjectId, string Name, ProfessionalServicesInsightReason Spike);
}
