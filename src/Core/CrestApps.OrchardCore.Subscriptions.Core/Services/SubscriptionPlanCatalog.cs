using CrestApps.OrchardCore.Checkout;
using CrestApps.OrchardCore.Checkout.Models;
using CrestApps.OrchardCore.Payments;
using CrestApps.OrchardCore.Products.Core.Models;
using CrestApps.OrchardCore.Products.Core.Services;
using CrestApps.OrchardCore.Subscriptions.Core.Models;
using CrestApps.OrchardCore.Subscriptions.Models;
using CrestApps.OrchardCore.Users;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Metadata;
using OrchardCore.ContentManagement.Records;
using OrchardCore.Modules;
using OrchardCore.Settings;
using YesSql;
using YesSql.Services;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.Subscriptions.Core.Services;

/// <summary>
/// Finds the plans, at each of their prices, that the plan of an agreement can be changed to.
/// </summary>
public sealed class SubscriptionPlanCatalog
{
    // A group is what a customer chooses from on one page.
    private const int MaxPlans = 200;

    private readonly IContentManager _contentManager;
    private readonly IContentDefinitionManager _definitions;
    private readonly ISession _session;
    private readonly IPriceResolver _prices;
    private readonly IRoleGrantPolicy _roles;
    private readonly ISiteService _siteService;
    private readonly IClock _clock;

    /// <summary>
    /// Initializes a new instance of the <see cref="SubscriptionPlanCatalog"/> class.
    /// </summary>
    /// <param name="contentManager">The content manager.</param>
    /// <param name="definitions">The content definitions, which say which content types are plans.</param>
    /// <param name="session">The session the plans are read with.</param>
    /// <param name="prices">What a plan costs.</param>
    /// <param name="roles">Which roles a purchase may give.</param>
    /// <param name="siteService">The site settings, for the currency of the store.</param>
    /// <param name="clock">The clock.</param>
    public SubscriptionPlanCatalog(
        IContentManager contentManager,
        IContentDefinitionManager definitions,
        ISession session,
        IPriceResolver prices,
        IRoleGrantPolicy roles,
        ISiteService siteService,
        IClock clock)
    {
        _contentManager = contentManager;
        _definitions = definitions;
        _session = session;
        _prices = prices;
        _roles = roles;
        _siteService = siteService;
        _clock = clock;
    }

    /// <summary>
    /// Finds the plans a subscriber of a plan can change between: the plan itself and the others of its group.
    /// </summary>
    /// <param name="current">The plan of the agreement, or <see langword="null"/> when it is gone.</param>
    /// <returns>The published plans.</returns>
    public async Task<IReadOnlyList<ContentItem>> FindPlansAsync(ContentItem current)
    {
        if (current is null)
        {
            return [];
        }

        // What is sold now, not the version that was bought.
        var published = await _contentManager.GetAsync(current.ContentItemId);
        var group = GetGroup(published ?? current);

        if (group is null)
        {
            return published is null ? [] : [published];
        }

        var types = (await _definitions.ListTypeDefinitionsAsync())
            .Where(type => type.Parts.Any(part => string.Equals(part.PartDefinition.Name, nameof(SubscriptionPart), StringComparison.Ordinal)))
            .Select(type => type.Name)
            .ToArray();
        var plans = await _session.Query<ContentItem, ContentItemIndex>(index => index.Published && index.ContentType.IsIn(types))
            .OrderBy(index => index.CreatedUtc)
            .Take(MaxPlans)
            .ListAsync();

        return [.. plans
            .Where(plan => string.Equals(GetGroup(plan), group, StringComparison.OrdinalIgnoreCase))
            .OrderBy(plan => plan.TryGet<SubscriptionPart>(out var part) ? part.Sort ?? int.MaxValue : int.MaxValue)];
    }

    /// <summary>
    /// Lists the offers of a plan, one for each price that recurs, in the currency of the agreement.
    /// </summary>
    /// <param name="subscription">The agreement.</param>
    /// <param name="plan">The plan.</param>
    /// <returns>The offers.</returns>
    public async Task<IReadOnlyList<SubscriptionPlanOffer>> GetOffersAsync(Subscription subscription, ContentItem plan)
    {
        ArgumentNullException.ThrowIfNull(subscription);
        ArgumentNullException.ThrowIfNull(plan);

        // A price somebody still has to set isn't one to move a paying customer to.
        if (plan.HasPlaceholderPrice())
        {
            return [];
        }

        var now = _clock.UtcNow;
        var listed = plan.TryGet<ProductPricePart>(out var pricing) ? pricing.Prices ?? [] : [];
        string[] priceIds = listed.Count == 0
            ? [null]
            : [.. listed.Where(price => price.IsAvailable(now) && price.Kind == PriceKind.Recurring && !price.AllowCustomAmount).Select(price => price.PriceId)];
        var offers = new List<SubscriptionPlanOffer>();

        foreach (var priceId in priceIds)
        {
            if (await CreateOfferAsync(subscription, plan, priceId) is { } offer)
            {
                offers.Add(offer);
            }
        }

        return offers;
    }

    private async Task<SubscriptionPlanOffer> CreateOfferAsync(Subscription subscription, ContentItem plan, string priceId)
    {
        var quantity = Math.Max(1, subscription.PlanQuantity);
        var pricing = await SubscriptionPlanPricing.ResolveAsync(_prices, _roles, plan, new CheckoutPriceSelection { PriceId = priceId, Quantity = quantity });

        // One that stops by itself after a number of cycles isn't something to change an open agreement to, and a price that
        // can't be taken as often as the agreement has it would change what is delivered.
        if (!pricing.CanBeBought || pricing.Recurrence.BillingCycleLimit > 0 || pricing.Price.Quantity != quantity)
        {
            return null;
        }

        var currency = string.IsNullOrEmpty(pricing.Price.Currency)
            ? (await _siteService.GetSettingsAsync<CheckoutSettings>()).Currency
            : pricing.Price.Currency;

        if (!string.Equals(currency, subscription.Currency, StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        var name = pricing.Price.Price?.Name;
        var title = string.IsNullOrWhiteSpace(name) ? plan.DisplayText : plan.DisplayText + " - " + name;
        var offer = new SubscriptionPlanOffer
        {
            Plan = plan,
            PriceId = priceId,
            Title = quantity > 1 ? title + " x " + quantity : title,
            Quantity = quantity,
            Amount = Money.Round(pricing.Price.Subtotal, currency),
            Currency = currency,
            BillingDuration = Math.Max(1, pricing.Recurrence.BillingDuration),
            DurationType = pricing.Recurrence.DurationType,
        };

        offer.IsCurrent = IsCurrent(subscription, offer);

        return offer;
    }

    // An agreement made before prices were recorded is on the price that bills what it bills.
    private static bool IsCurrent(Subscription subscription, SubscriptionPlanOffer offer)
        => string.Equals(subscription.ReferenceId, offer.Plan.ContentItemId, StringComparison.Ordinal) &&
            (string.IsNullOrEmpty(subscription.PriceId)
                ? string.IsNullOrEmpty(offer.PriceId) || (SubscriptionPlanChanges.HasSameInterval(subscription, offer) && offer.Amount == subscription.Amount)
                : string.Equals(subscription.PriceId, offer.PriceId, StringComparison.Ordinal));

    private static string GetGroup(ContentItem plan)
        => plan.TryGet<SubscriptionPart>(out var part) && !string.IsNullOrWhiteSpace(part.PlanGroup) ? part.PlanGroup.Trim() : null;
}
