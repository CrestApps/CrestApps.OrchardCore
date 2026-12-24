using System.Globalization;
using CrestApps.Core;
using CrestApps.OrchardCore.Agreements.Models;
using CrestApps.OrchardCore.Agreements.Services;
using CrestApps.OrchardCore.Calendars.Recurrence;
using CrestApps.OrchardCore.Currencies;
using CrestApps.OrchardCore.WorkOrders.Models;
using Microsoft.Extensions.Localization;
using NodaTime;
using NodaTime.Extensions;

namespace CrestApps.OrchardCore.WorkOrders.Core.Services;

/// <summary>
/// Says the visits of an agreement in words, for what a customer signs: how often each one is made, and what it costs.
/// </summary>
internal sealed class WorkOrderAgreementPartDescriber : IAgreementPartDescriber
{
    internal readonly IStringLocalizer S;

    public WorkOrderAgreementPartDescriber(IStringLocalizer<WorkOrderAgreementPartDescriber> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public string PartName
        => nameof(WorkOrderAgreementTerms);

    /// <inheritdoc/>
    /// <remarks>An amendment only says that other terms changed: a visit's address and contact are personal data.</remarks>
    public Task<IReadOnlyList<AgreementPartChange>> DescribeAsync(Agreement before, Agreement after, CancellationToken cancellationToken = default)
        => Task.FromResult<IReadOnlyList<AgreementPartChange>>([]);

    /// <inheritdoc/>
    public Task<IReadOnlyList<string>> DescribeTermsAsync(Agreement agreement, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(agreement);

        if (!agreement.TryGet<WorkOrderAgreementTerms>(out var terms) || terms is null)
        {
            return Task.FromResult<IReadOnlyList<string>>([]);
        }

        var lines = (terms.Schedules ?? []).Select(Describe).ToList();

        if (terms.Pricing == AgreementPricing.PerVisit)
        {
            // The invoice of a visit adds tax to its price, whatever the site's prices are.
            lines.Add(S["Each visit is invoiced at {0}, and tax is added where it applies", CurrencyFormat.WithCode(terms.PricePerVisit, agreement.Currency)]);
        }
        else if (lines.Count > 0)
        {
            lines.Add(S["The visits are included in the price"]);
        }

        return Task.FromResult<IReadOnlyList<string>>(lines);
    }

    private string Describe(AgreementSchedule schedule)
    {
        var name = string.IsNullOrWhiteSpace(schedule.Name) ? S["Visits"].Value : schedule.Name.Trim();

        if (!RecurrenceRule.TryParse(schedule.Rule, out var rule, out _))
        {
            return S["{0}: visits by the rule {1}", name, schedule.Rule];
        }

        var often = Frequency(rule);
        var hasPlainDays = rule.Frequency == RecurrenceFrequency.Weekly && rule.ByDay.All(day => day.Ordinal == 0);

        if (hasPlainDays && rule.ByDay.Count > 0)
        {
            often = S["{0} on {1}", often, string.Join(", ", rule.ByDay.Select(day => CultureInfo.CurrentCulture.DateTimeFormat.GetDayName(day.Day.ToDayOfWeek())))];
        }

        if (rule.Count is { } count)
        {
            often = S["{0}, {1} times", often, count];
        }
        else if (rule.Until is { } until)
        {
            often = S["{0}, until {1}", often, until.ToString("d", CultureInfo.CurrentCulture)];
        }

        // Which days exactly is more than a few words say, so the rule itself is stated as well.
        return !hasPlainDays && rule.ByDay.Count > 0 || rule.ByMonthDay.Count > 0 || rule.ByMonth.Count > 0 || rule.BySetPosition.Count > 0
            ? S["{0}: a visit {1} (rule {2})", name, often, schedule.Rule]
            : S["{0}: a visit {1}", name, often];
    }

    private string Frequency(RecurrenceRule rule)
        => (rule.Frequency, rule.Interval) switch
        {
            (RecurrenceFrequency.Daily, 1) => S["every day"],
            (RecurrenceFrequency.Daily, var days) => S["every {0} days", days],
            (RecurrenceFrequency.Weekly, 1) => S["every week"],
            (RecurrenceFrequency.Weekly, var weeks) => S["every {0} weeks", weeks],
            (RecurrenceFrequency.Monthly, 1) => S["every month"],
            (RecurrenceFrequency.Monthly, var months) => S["every {0} months", months],
            (_, 1) => S["every year"],
            (_, var years) => S["every {0} years", years],
        };
}
