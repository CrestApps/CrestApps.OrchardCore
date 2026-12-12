using CrestApps.Core.Handlers;
using CrestApps.Core.Models;
using CrestApps.OrchardCore.Invoicing;
using CrestApps.OrchardCore.Invoicing.Core;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Invoicing.Services;
using CrestApps.OrchardCore.Omnichannel.Core;
using CrestApps.OrchardCore.Omnichannel.Core.Models;
using CrestApps.OrchardCore.Parties.Models;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using OrchardCore.ContentManagement;
using OrchardCore.Environment.Shell.Scope;
using OrchardCore.Lists.Models;
using OrchardCore.Modules;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.Omnichannel.Managements.Quotes;

/// <summary>
/// Links opportunities and the estimates quoted for them (plan M04 item 4): a quote is created from an opportunity for
/// its account, and the opportunity keeps the one-time and monthly recurring amounts of its primary quote: the accepted
/// one, else the newest one still open.
/// </summary>
public sealed class OpportunityQuoteService
{
    /// <summary>
    /// The most quotes of one opportunity read to choose its primary quote.
    /// </summary>
    public const int MaxQuotes = 100;

    private readonly IEstimateManager _estimates;
    private readonly IContentManager _contentManager;
    private readonly ISiteService _siteService;

    public OpportunityQuoteService(IEstimateManager estimates, IContentManager contentManager, ISiteService siteService)
    {
        _estimates = estimates;
        _contentManager = contentManager;
        _siteService = siteService;
    }

    /// <summary>
    /// Creates a draft quote for an opportunity, billed to the account that contains it, and links both.
    /// </summary>
    /// <param name="opportunity">The opportunity.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The draft estimate, or <see langword="null"/> when the content item is not an opportunity.</returns>
    public async Task<Estimate> CreateQuoteAsync(ContentItem opportunity, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(opportunity);

        if (!opportunity.Has<OpportunityPart>())
        {
            return null;
        }

        var settings = await _siteService.GetSettingsAsync<InvoicingSettings>();
        var estimate = await _estimates.NewAsync(cancellationToken: cancellationToken);

        estimate.OpportunityId = opportunity.ContentItemId;
        estimate.Reference = string.IsNullOrWhiteSpace(opportunity.DisplayText) ? null : opportunity.DisplayText.Trim();
        estimate.Currency = settings.DefaultCurrency;
        estimate.PricesIncludeTax = settings.PricesIncludeTax;

        if (opportunity.TryGet<ContainedPart>(out var contained) && !string.IsNullOrEmpty(contained.ListContentItemId))
        {
            estimate.BillTo.Party = new PartyRef(PartyKinds.Account, contained.ListContentItemId);
        }

        await _estimates.CreateAsync(estimate, cancellationToken);

        return estimate;
    }

    /// <summary>
    /// Lists the quotes of an opportunity, newest first.
    /// </summary>
    /// <param name="opportunityId">The opportunity's content item id.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The quotes.</returns>
    public async Task<IReadOnlyList<Estimate>> ListQuotesAsync(string opportunityId, CancellationToken cancellationToken = default)
        => string.IsNullOrEmpty(opportunityId)
            ? []
            : (await _estimates.PageAsync(1, MaxQuotes, new EstimateQuery { OpportunityId = opportunityId }, cancellationToken)).Entries.ToList();

    /// <summary>
    /// Picks the quote whose amounts an opportunity shows: the newest accepted or invoiced one, else the newest one that
    /// is a draft, waiting for approval or sent.
    /// </summary>
    /// <param name="quotes">The opportunity's quotes, newest first.</param>
    /// <returns>The quote, or <see langword="null"/>.</returns>
    public static Estimate PrimaryOf(IEnumerable<Estimate> quotes)
    {
        var list = (quotes ?? []).ToList();

        return list.FirstOrDefault(quote => quote.Status is EstimateStatus.Accepted or EstimateStatus.Invoiced)
            ?? list.FirstOrDefault(quote => quote.Status is EstimateStatus.Draft or EstimateStatus.PendingApproval or EstimateStatus.Sent);
    }

    /// <summary>
    /// Copies the amounts of an opportunity's primary quote onto the opportunity, or clears them when it has none.
    /// </summary>
    /// <param name="opportunityId">The opportunity's content item id.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>Whether the opportunity changed.</returns>
    public async Task<bool> SyncAsync(string opportunityId, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrEmpty(opportunityId) ||
            await _contentManager.GetAsync(opportunityId, VersionOptions.Latest) is not { } opportunity ||
            !opportunity.TryGet<OpportunityPart>(out var part))
        {
            return false;
        }

        var primary = PrimaryOf(await ListQuotesAsync(opportunityId, cancellationToken));
        var oneTime = primary?.Totals?.Total;
        var recurring = primary?.MonthlyRecurringTotal;

        if (part.PrimaryQuoteId == primary?.ItemId && part.OneTimeAmount == oneTime && part.RecurringAmount == recurring && part.QuoteCurrency == primary?.Currency)
        {
            return false;
        }

        part.PrimaryQuoteId = primary?.ItemId;
        part.OneTimeAmount = oneTime;
        part.RecurringAmount = recurring;
        part.QuoteCurrency = primary?.Currency;
        part.Apply();

        await _contentManager.UpdateAsync(opportunity);

        return true;
    }

    /// <summary>
    /// Syncs an opportunity after the request's work is saved, so the estimate that changed is in the index.
    /// </summary>
    /// <param name="opportunityId">The opportunity's content item id.</param>
    public static void SyncLater(string opportunityId)
    {
        if (string.IsNullOrEmpty(opportunityId))
        {
            return;
        }

        ShellScope.AddDeferredTask(scope => scope.ServiceProvider.GetRequiredService<OpportunityQuoteService>().SyncAsync(opportunityId));
    }
}

/// <summary>
/// Keeps an opportunity's quote amounts in step when one of its quotes is sent, answered, expires or is invoiced.
/// </summary>
internal sealed class OpportunityQuoteObserver : IEstimateObserver
{
    public Task SentAsync(Estimate estimate, CancellationToken cancellationToken = default)
        => Sync(estimate);

    public Task AcceptedAsync(Estimate estimate, CancellationToken cancellationToken = default)
        => Sync(estimate);

    public Task DeclinedAsync(Estimate estimate, CancellationToken cancellationToken = default)
        => Sync(estimate);

    public Task ExpiredAsync(Estimate estimate, CancellationToken cancellationToken = default)
        => Sync(estimate);

    public Task ConvertedAsync(Estimate estimate, Invoice invoice, CancellationToken cancellationToken = default)
        => Sync(estimate);

    private static Task Sync(Estimate estimate)
    {
        OpportunityQuoteService.SyncLater(estimate?.OpportunityId);

        return Task.CompletedTask;
    }
}

/// <summary>
/// Keeps an opportunity's quote amounts in step when one of its draft quotes is created, changed or deleted.
/// </summary>
internal sealed class OpportunityQuoteHandler : CatalogEntryHandlerBase<Estimate>
{
    public override Task CreatedAsync(CreatedContext<Estimate> context, CancellationToken cancellationToken = default)
        => Sync(context.Model);

    public override Task UpdatedAsync(UpdatedContext<Estimate> context, CancellationToken cancellationToken = default)
        => Sync(context.Model);

    public override Task DeletedAsync(DeletedContext<Estimate> context, CancellationToken cancellationToken = default)
        => Sync(context.Model);

    private static Task Sync(Estimate estimate)
    {
        OpportunityQuoteService.SyncLater(estimate?.OpportunityId);

        return Task.CompletedTask;
    }
}
