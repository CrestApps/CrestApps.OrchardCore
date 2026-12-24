using System.Globalization;
using CrestApps.OrchardCore.Agreements.Invoicing.Models;
using CrestApps.OrchardCore.Agreements.Models;
using CrestApps.OrchardCore.Currencies;
using CrestApps.OrchardCore.Proposals.Models;
using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.Proposals.Services;

/// <summary>
/// Says the terms of a proposal's agreement in words, for the document the client signs.
/// </summary>
internal sealed class ProposalSummary
{
    internal readonly IStringLocalizer S;

    public ProposalSummary(IStringLocalizer<ProposalSummary> stringLocalizer)
    {
        S = stringLocalizer;
    }

    public List<string> Describe(Agreement agreement, ProposalOffer offer, AgreementBillingForecast forecast, DateOnly today, AgreementCollectionMode collectionMode, string waiverName, IEnumerable<string> partTerms = null, bool pricesIncludeTax = false)
    {
        ArgumentNullException.ThrowIfNull(agreement);
        ArgumentNullException.ThrowIfNull(offer);

        var lines = new List<string>
        {
            S["Agreement: {0}", agreement.Name],
            offer.StartDate is { } start ? S["Starts on {0}", Day(start)] : S["Starts on the day you sign"],
            Term(offer),
        };

        lines.AddRange((agreement.Entitlements ?? []).Select(entitlement => Describe(entitlement, agreement.Currency, pricesIncludeTax)));

        if (agreement.Hours is { Kind: not AgreementHoursKind.None } hours)
        {
            lines.Add(hours.Kind == AgreementHoursKind.Block
                ? S["Included: a block of {0} hours", Number(hours.Hours)]
                : S["Included: {0} hours each month", Number(hours.Hours)]);
        }

        // What other modules keep on the agreement, such as its visits and what each costs.
        lines.AddRange(partTerms ?? []);
        lines.AddRange(DescribeRecurring(agreement, offer, forecast, today));
        lines.Add(Renewal(agreement));
        lines.Add(collectionMode == AgreementCollectionMode.AutoPay
            ? S["Recurring charges are charged to your default payment method when they are due"]
            : S["Recurring charges are invoiced when they are due"]);

        if (!string.IsNullOrEmpty(waiverName))
        {
            lines.Add(S["{0} applies as well", waiverName]);
        }

        return lines;
    }

    // How each recurring line is billed, and what it comes to: the first and the last charge, and all of them together.
    private IEnumerable<string> DescribeRecurring(Agreement agreement, ProposalOffer offer, AgreementBillingForecast forecast, DateOnly today)
    {
        var additions = agreement.Additions ?? [];

        if (additions.Count == 0 || forecast is null)
        {
            yield break;
        }

        yield return S["Recurring prices are for a calendar month, quarter or year"];

        if (additions.Exists(addition => addition.ProRata == AdditionProRata.Daily))
        {
            yield return S["A part of a month, quarter or year is billed by its days: the price times the days that are covered, divided by all days of it"];
        }

        foreach (var addition in additions)
        {
            if (addition.ProRata != AdditionProRata.Daily)
            {
                yield return S["{0} is billed for the whole month, quarter or year, also when it covers only a part of it", addition.Description];
            }

            if (addition.Timing == AdditionTiming.Arrears)
            {
                yield return S["{0} is billed at the end of each period", addition.Description];
            }

            if (!string.IsNullOrEmpty(addition.QuantitySource))
            {
                yield return S["{0} is counted for each period and billed for that number. Today it is {1}, which the amounts here are for", addition.Description, Number(addition.Quantity)];
            }

            if (addition.Start is { } first)
            {
                yield return S["{0} starts on {1}", addition.Description, Day(first)];
            }

            if (offer.LineMonths.TryGetValue(addition.Id, out var months))
            {
                yield return months == 1 ? S["{0} runs for 1 month", addition.Description] : S["{0} runs for {1} months", addition.Description, months];
            }
            else if (addition.End is { } last)
            {
                yield return S["{0} ends on {1}", addition.Description, Day(last)];
            }

            var charges = forecast.Charges.Where(charge => string.Equals(charge.AdditionId, addition.Id, StringComparison.Ordinal)).ToList();

            if (charges.Count > 0)
            {
                yield return DescribeCharges(addition, charges, agreement.Currency, offer, today);
            }
        }

        var hasEnd = offer.EndDate is not null || offer.TermMonths is not null;

        if (hasEnd && additions.Count > 1 && forecast.Charges.Count > 0)
        {
            yield return S["All recurring charges over the term together: {0}", Money(forecast.Charges.Sum(charge => charge.Total), agreement.Currency)];
        }

        if (forecast.Charges.Any(charge => charge.Tax != 0m))
        {
            yield return S["These amounts include tax at the rates of {0}. Each invoice uses the rates of its own day", Day(today)];
        }

        if (offer.RenewsAgreementId is not null && additions.Exists(addition => addition.ProRata != AdditionProRata.Daily))
        {
            yield return S["A month, quarter or year that the agreement you renew has billed whole isn't billed again"];
        }
    }

    private string DescribeCharges(AgreementAddition addition, List<AgreementBillingForecastCharge> charges, string currency, ProposalOffer offer, DateOnly today)
    {
        var (first, last) = (charges[0], charges[^1]);
        var hasEnd = offer.EndDate is not null || offer.TermMonths is not null || addition.End is not null || offer.LineMonths.ContainsKey(addition.Id);
        var what = offer.StartDate is null ? S["{0}, if you sign on {1}", addition.Description, Day(today)].Value : addition.Description;

        if (!hasEnd)
        {
            var regular = charges.Find(charge => !charge.IsPart) ?? last;

            return S["{0}: first {1} for {2} to {3}, then {4}", what, Money(first.Total, currency), Day(first.First), Day(first.Last), Every(addition.Frequency, Money(regular.Total, currency))];
        }

        return charges.Count == 1
            ? S["{0}: {1} once, for {2} to {3}", what, Money(first.Total, currency), Day(first.First), Day(first.Last)]
            : S["{0}: {1} charges, the first {2} for {3} to {4}, the last {5} for {6} to {7}, together {8}", what, charges.Count, Money(first.Total, currency), Day(first.First), Day(first.Last), Money(last.Total, currency), Day(last.First), Day(last.Last), Money(charges.Sum(charge => charge.Total), currency)];
    }

    private string Every(AdditionFrequency frequency, string what)
        => frequency switch
        {
            AdditionFrequency.Quarter => S["{0} each quarter", what],
            AdditionFrequency.Year => S["{0} each year", what],
            _ => S["{0} each month", what],
        };

    public string Term(ProposalOffer offer)
        => offer switch
        {
            { EndDate: { } end } => S["Runs until {0}", Day(end)],
            { TermMonths: 1 } => S["Runs for 1 month"],
            { TermMonths: { } months } => S["Runs for {0} months", months],
            _ => S["Runs until it is canceled"],
        };

    public string Renewal(Agreement agreement)
    {
        var policy = agreement.RenewalPolicy;

        if (policy is not { AutoRenew: true } and not { ByProposal: true })
        {
            return S["It doesn't renew by itself"];
        }

        if (policy.ByProposal)
        {
            return S["Before it ends, you are sent a renewal proposal; it renews only when you sign that"];
        }

        var term = policy.TermMonths is { } months ? S["It renews by itself for {0} months at a time", months].Value : S["It renews by itself for as long as the term before"].Value;

        return policy.UpliftPercent == 0m
            ? S["{0}, at the same prices", term]
            : policy.UpliftPercent > 0m
                ? S["{0}, with recurring prices raised by {1}% each time", term, Number(policy.UpliftPercent)]
                : S["{0}, with recurring prices lowered by {1}% each time", term, Number(-policy.UpliftPercent)];
    }

    /// <summary>
    /// The included hours of an agreement in words, such as "10 hours each month".
    /// </summary>
    public string IncludedHours(Agreement agreement)
        => (agreement.Entitlements ?? []).FirstOrDefault(entitlement => entitlement.Kind == EntitlementKind.Hours) is { } hours
            ? Every(hours.Period, S["{0} hours", Number(hours.Amount / 60m)])
            : null;

    public static string Money(decimal amount, string currency)
        => CurrencyFormat.WithCode(amount, currency);

    public static string Day(DateOnly date)
        => date.ToString("d", CultureInfo.CurrentCulture);

    private string Describe(AgreementEntitlement entitlement, string currency, bool pricesIncludeTax)
    {
        var what = entitlement.Kind switch
        {
            EntitlementKind.Hours => S["{0} hours", Number(entitlement.Amount / 60m)].Value,
            EntitlementKind.Money => S["work worth {0}", Money(entitlement.Amount, currency)].Value,
            EntitlementKind.Incidents => S["{0} incidents", Number(entitlement.Amount)].Value,
            _ => S["as much work as needed"].Value,
        };
        var parts = new List<string>
        {
            S["Included: {0}", entitlement.Kind == EntitlementKind.Unlimited ? what : Every(entitlement.Period, what)],
        };

        if (entitlement.Rollover?.Mode == RolloverMode.Carry)
        {
            parts.Add(S["what is left carries over"]);
        }
        else if (entitlement.Rollover?.Mode == RolloverMode.CarryCapped)
        {
            parts.Add(S["up to {0}% of what is left carries over", entitlement.Rollover.CapPercent ?? 0]);
        }

        if (entitlement.OverageRate is { } rate)
        {
            parts.Add(entitlement.Kind == EntitlementKind.Incidents
                ? S["each incident past that is {0}", Money(rate, currency)]
                : S["each hour past that is {0}", Money(rate, currency)]);
        }

        // A top-up is bought without asking the client again, so they agree to it here.
        if (entitlement.TopUp is { Price: > 0m } topUp)
        {
            var amount = entitlement.Kind == EntitlementKind.Hours ? S["{0} hours", Number(topUp.Amount / 60m)].Value : Number(topUp.Amount);

            parts.Add(S["when {0}% is used, {1} more are bought for {2}", topUp.ThresholdPercent, amount, Money(topUp.Price, currency)]);
        }

        // Hours past it and top-ups are invoiced at these prices, by the site's setting.
        if (!pricesIncludeTax && (entitlement.OverageRate is > 0m || entitlement.TopUp is { Price: > 0m }))
        {
            parts.Add(S["tax is added where it applies"]);
        }

        return string.Join("; ", parts);
    }

    private string Every(EntitlementPeriod period, string what)
        => period switch
        {
            EntitlementPeriod.Month => S["{0} each month", what],
            EntitlementPeriod.Quarter => S["{0} each quarter", what],
            EntitlementPeriod.Year => S["{0} each year", what],
            _ => S["{0} over the whole term", what],
        };

    private static string Number(decimal value)
        => value.ToString("0.##", CultureInfo.CurrentCulture);
}
