using CrestApps.OrchardCore.Commerce;
using CrestApps.OrchardCore.Subscriptions.Core.Models;
using CrestApps.OrchardCore.Subscriptions.Core.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Localization;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Metadata;
using OrchardCore.ContentManagement.Records;
using YesSql;
using YesSql.Services;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.Subscriptions.Services;

/// <summary>
/// The setup guide step that asks for the prices of the plans a recipe added with examples. A site without published
/// plans doesn't have it.
/// </summary>
internal sealed class PlanPricesSetupStep : IStoreSetupStep
{
    private const int MaximumPlans = 100;

    private readonly IContentDefinitionManager _contentDefinitionManager;
    private readonly ISession _session;
    private readonly LinkGenerator _linkGenerator;
    private readonly IHttpContextAccessor _httpContextAccessor;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="PlanPricesSetupStep"/> class.
    /// </summary>
    /// <param name="contentDefinitionManager">The content definition manager, for the types of plans.</param>
    /// <param name="session">The session the plans are read with.</param>
    /// <param name="linkGenerator">The link generator.</param>
    /// <param name="httpContextAccessor">The HTTP context accessor.</param>
    /// <param name="stringLocalizer">The localizer.</param>
    public PlanPricesSetupStep(
        IContentDefinitionManager contentDefinitionManager,
        ISession session,
        LinkGenerator linkGenerator,
        IHttpContextAccessor httpContextAccessor,
        IStringLocalizer<PlanPricesSetupStep> stringLocalizer)
    {
        _contentDefinitionManager = contentDefinitionManager;
        _session = session;
        _linkGenerator = linkGenerator;
        _httpContextAccessor = httpContextAccessor;
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public string Name
        => "plan-prices";

    /// <inheritdoc/>
    public int Order
        => 61;

    /// <inheritdoc/>
    public async Task<StoreSetupStepDescription> DescribeAsync(CancellationToken cancellationToken = default)
    {
        var plans = await ListPlansAsync(cancellationToken);

        if (plans.Count == 0)
        {
            return null;
        }

        var undecided = plans.Where(plan => plan.HasPlaceholderPrice()).ToArray();

        return new StoreSetupStepDescription
        {
            Title = S["Decide the prices of your plans"],
            Description = S["Plans that came with the site have example prices. Change each to what you sell it at, or tick 'This is the price I sell it at'. You can try a plan with an example price in test mode, but nobody can buy it with real money."],
            IsDone = undecided.Length == 0,
            Status = undecided.Length == 0
                ? S.Plural(plans.Count, "1 plan is on sale, at a price you decided.", "{0} plans are on sale, at prices you decided.")
                : S.Plural(undecided.Length, "1 plan still has an example price.", "{0} plans still have an example price."),
            Url = undecided.Length == 0 ? null : _linkGenerator.GetPathByName(_httpContextAccessor.HttpContext, "EditContentItem", new { contentItemId = undecided[0].ContentItemId }),
            UrlText = undecided.Length == 0 ? null : S["Decide the price of '{0}'", undecided[0].DisplayText],
        };
    }

    private async Task<IReadOnlyList<ContentItem>> ListPlansAsync(CancellationToken cancellationToken)
    {
        var types = (await _contentDefinitionManager.ListTypeDefinitionsAsync())
            .Where(type => type.Parts.Any(part => part.PartDefinition?.Name == nameof(SubscriptionPart)))
            .Select(type => type.Name)
            .ToArray();

        return types.Length == 0
            ? []
            : [.. await _session.Query<ContentItem, ContentItemIndex>(index => index.ContentType.IsIn(types) && index.Published)
                .OrderBy(index => index.DisplayText)
                .Take(MaximumPlans)
                .ListAsync(cancellationToken)];
    }
}
