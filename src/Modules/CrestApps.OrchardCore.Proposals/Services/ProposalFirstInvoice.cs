using CrestApps.OrchardCore.Invoicing.Core.Services;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Invoicing.Services;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.Proposals.Models;
using Microsoft.Extensions.Localization;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.Proposals.Services;

/// <summary>
/// Works out what accepting a proposal invoices first, with the prepayments it promises to deduct.
/// </summary>
internal sealed class ProposalFirstInvoice
{
    private const int PageSize = 200;

    private readonly IInvoicePrepaymentService _prepayments;
    private readonly IDocumentCalculator _calculator;
    private readonly IEstimateStore _estimates;
    private readonly ISiteService _siteService;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="ProposalFirstInvoice"/> class.
    /// </summary>
    public ProposalFirstInvoice(
        IInvoicePrepaymentService prepayments,
        IDocumentCalculator calculator,
        IEstimateStore estimates,
        ISiteService siteService,
        IStringLocalizer<ProposalFirstInvoice> stringLocalizer)
    {
        _prepayments = prepayments;
        _calculator = calculator;
        _estimates = estimates;
        _siteService = siteService;
        S = stringLocalizer;
    }

    /// <summary>
    /// Sets the first invoice of an offer. After the client signs it is too late to find out that it can never be made.
    /// </summary>
    /// <param name="estimate">The proposal.</param>
    /// <param name="terms">Its terms.</param>
    /// <param name="offer">The offer; updated.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>Why the first invoice could never be made, or <see langword="null"/>.</returns>
    public async Task<string> SetAsync(Estimate estimate, ProposalTerms terms, ProposalOffer offer, CancellationToken cancellationToken = default)
    {
        estimate.PrepaymentCredits = [];

        if (!EstimateSections.OneTimeLines(estimate).Any(line => line.HasAmount))
        {
            estimate.OnAcceptance = EstimateConversion.None;

            return null;
        }

        var total = estimate.Totals?.Total ?? 0m;

        // Accepting is what makes the first invoice.
        if (estimate.OnAcceptance == EstimateConversion.None)
        {
            estimate.OnAcceptance = EstimateConversion.Full;
        }

        offer.IssueFirstInvoice = terms.IssueFirstInvoice;

        if (estimate.OnAcceptance == EstimateConversion.Deposit)
        {
            // What was paid before is deducted from the final invoice then, which staff make once the work is done.
            offer.FirstInvoiceTotal = estimate.DepositAmount is > 0m and var deposit
                ? deposit
                : Math.Round(total * (estimate.DepositPercent ?? 0m) / 100m, 2, MidpointRounding.AwayFromZero);

            return offer.FirstInvoiceTotal > 0m ? null : S["Say how much the deposit is, or choose what accepting does without one."].Value;
        }

        // What becomes an order when it is accepted is paid with the order, not on this invoice.
        var toOrder = EstimateOrders.GetOrderedOnAcceptance(estimate);

        if (!EstimateOrders.GetLinesToInvoice(estimate, toOrder).Any(line => line.HasAmount))
        {
            estimate.OnAcceptance = EstimateConversion.None;

            return null;
        }

        total = await EstimateOrders.GetTotalToInvoiceAsync(_calculator, estimate, toOrder, await _siteService.GetSettingsAsync<InvoicingSettings>(), cancellationToken);

        if (terms.DeductPrepayments && estimate.BillTo?.Party is { IsEmpty: false } party)
        {
            var promised = await ListPromisedAsync(estimate, party, cancellationToken);
            var left = total;

            foreach (var prepayment in await _prepayments.ListAvailableAsync(party, estimate.Currency, cancellationToken))
            {
                var amount = Math.Min(prepayment.AmountPaid, left);

                if (amount <= 0m)
                {
                    break;
                }

                if (promised.Contains(prepayment.ItemId))
                {
                    continue;
                }

                estimate.PrepaymentCredits.Add(new EstimatePrepaymentCredit
                {
                    InvoiceId = prepayment.ItemId,
                    InvoiceNumber = prepayment.Number,
                    Amount = amount,
                });
                left -= amount;
            }

            total = left;
        }

        offer.FirstInvoiceTotal = total;

        return null;
    }

    // The prepayments another proposal deducts already, one the client can still sign or one that is accepted and not
    // converted yet: one payment isn't promised twice.
    private async Task<HashSet<string>> ListPromisedAsync(Estimate estimate, PartyRef party, CancellationToken cancellationToken)
    {
        var promised = new HashSet<string>(StringComparer.Ordinal);

        foreach (var status in new[] { EstimateStatus.Sent, EstimateStatus.Accepted })
        {
            for (var page = 1; ; page++)
            {
                var entries = ((await _estimates.PageAsync(page, PageSize, new EstimateQuery { BillTo = [party], Status = status }, cancellationToken)).Entries ?? []).ToList();

                promised.UnionWith(entries
                    .Where(other => !string.Equals(other.ItemId, estimate.ItemId, StringComparison.Ordinal) && other.GetProposalConversion() is not { ConvertedUtc: not null })
                    .SelectMany(other => other.PrepaymentCredits ?? [])
                    .Select(credit => credit.InvoiceId));

                if (entries.Count < PageSize)
                {
                    break;
                }
            }
        }

        return promised;
    }
}
