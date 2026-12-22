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

    public List<string> Describe(Agreement agreement, ProposalOffer offer, AgreementCollectionMode collectionMode, string waiverName)
    {
        ArgumentNullException.ThrowIfNull(agreement);
        ArgumentNullException.ThrowIfNull(offer);

        var lines = new List<string>
        {
            S["Agreement: {0}", agreement.Name],
            offer.StartDate is { } start ? S["Starts on {0}", Day(start)] : S["Starts on the day you sign"],
            Term(offer),
        };

        lines.AddRange((agreement.Entitlements ?? []).Select(entitlement => Describe(entitlement, agreement.Currency)));

        if (agreement.Hours is { Kind: not AgreementHoursKind.None } hours)
        {
            lines.Add(hours.Kind == AgreementHoursKind.Block
                ? S["Included: a block of {0} hours", Number(hours.Hours)]
                : S["Included: {0} hours each month", Number(hours.Hours)]);
        }

        lines.AddRange((agreement.Additions ?? [])
            .Where(addition => addition.Timing == AdditionTiming.Arrears)
            .Select(addition => S["{0} is billed at the end of each period", addition.Description].Value));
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

    private string Describe(AgreementEntitlement entitlement, string currency)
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
