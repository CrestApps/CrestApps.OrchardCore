using CrestApps.OrchardCore.Agreements.Models;
using CrestApps.OrchardCore.Core.Liquid;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Proposals.Models;
using Fluid;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Proposals.Services;

/// <summary>
/// Fills in the merge fields of a proposal's terms, once, when it is sent. The terms are plain text, so nothing in a value
/// is encoded here.
/// </summary>
internal sealed class ProposalTermsRenderer
{
    private readonly ILocalClock _localClock;
    private readonly ProposalSummary _summary;
    internal readonly IStringLocalizer S;

    public ProposalTermsRenderer(
        ILocalClock localClock,
        ProposalSummary summary,
        IStringLocalizer<ProposalTermsRenderer> stringLocalizer)
    {
        _localClock = localClock;
        _summary = summary;
        S = stringLocalizer;
    }

    /// <summary>
    /// Renders the terms, or returns <see langword="null"/> with the reason when they can't be.
    /// </summary>
    public async Task<(string Text, string Error)> RenderAsync(Estimate estimate, ProposalOffer offer, Agreement agreement)
    {
        var source = estimate.Terms;

        if (!RestrictedLiquid.HasLiquid(source))
        {
            return (source, null);
        }

        if (!RestrictedLiquid.TryValidate(source, out var error))
        {
            return (null, S["The terms can't be filled in: {0}", error]);
        }

        var values = GetValues(estimate, offer, agreement);

        // A field that doesn't exist would leave a blank in a contract, so it stops the proposal instead.
        if (ProposalMergeFields.FindUnknown(source, values) is { Count: > 0 } unknown)
        {
            return (null, S["The terms use merge fields that don't exist or have nothing to say here: {0}.", string.Join(", ", unknown)]);
        }

        try
        {
            var text = await RestrictedLiquid.RenderAsync(
                source,
                values.Select(group => KeyValuePair.Create(group.Key, LiquidModelValues.Create(group.Value, RestrictedLiquid.Options))),
                NullEncoder.Default,
                await RestrictedLiquidContexts.CreateAsync(_localClock, S));

            return text is null ? (null, S["The terms can't be filled in. Check their merge fields."]) : (text.Trim(), null);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            return (null, S["The terms can't be filled in: {0}", exception.Message]);
        }
    }

    internal Dictionary<string, Dictionary<string, string>> GetValues(Estimate estimate, ProposalOffer offer, Agreement agreement)
    {
        var hours = (agreement?.Entitlements ?? []).FirstOrDefault(entitlement => entitlement.Kind == EntitlementKind.Hours);
        var recurring = (estimate.RecurringTotals ?? []).Select(total => total.Frequency switch
        {
            EstimateRecurringFrequency.Quarter => S["{0} each quarter", ProposalSummary.Money(total.Total, estimate.Currency)].Value,
            EstimateRecurringFrequency.Year => S["{0} each year", ProposalSummary.Money(total.Total, estimate.Currency)].Value,
            _ => S["{0} each month", ProposalSummary.Money(total.Total, estimate.Currency)].Value,
        });

        return new Dictionary<string, Dictionary<string, string>>(StringComparer.Ordinal)
        {
            ["Client"] = new(StringComparer.Ordinal)
            {
                ["Name"] = estimate.BillTo?.Contact?.Name,
                ["SignerName"] = offer.Signer.Name,
                ["Email"] = offer.Signer.Email,
            },
            ["Proposal"] = new(StringComparer.Ordinal)
            {
                ["Number"] = estimate.Number,
                ["Date"] = estimate.IssueDate is { } issued ? ProposalSummary.Day(issued) : null,
                ["ValidUntil"] = estimate.ExpiryDate is { } expiry ? ProposalSummary.Day(expiry) : null,
                ["OneTimeTotal"] = ProposalSummary.Money(estimate.Totals?.Total ?? 0m, estimate.Currency),
            },
            ["Plan"] = new(StringComparer.Ordinal)
            {
                ["Name"] = agreement?.Name,
                ["Price"] = string.Join(", ", recurring),
                ["IncludedHours"] = agreement is null ? null : _summary.IncludedHours(agreement) ?? S["none"].Value,
                ["OverageRate"] = hours?.OverageRate is { } rate ? ProposalSummary.Money(rate, estimate.Currency) : null,
            },
            ["Term"] = new(StringComparer.Ordinal)
            {
                ["StartDate"] = agreement is null ? null : offer.StartDate is { } start ? ProposalSummary.Day(start) : S["the day you sign"].Value,
                ["Length"] = agreement is null ? null : _summary.Term(offer),
                ["Renewal"] = agreement is null ? null : _summary.Renewal(agreement),
            },
        };
    }
}
