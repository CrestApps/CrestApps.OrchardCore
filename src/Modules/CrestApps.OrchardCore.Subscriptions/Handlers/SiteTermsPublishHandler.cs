using CrestApps.OrchardCore.Subscriptions.Core.Models;
using CrestApps.OrchardCore.Subscriptions.Core.Services;
using Microsoft.Extensions.Localization;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Handlers;
using OrchardCore.DisplayManagement.ModelBinding;

namespace CrestApps.OrchardCore.Subscriptions.Handlers;

/// <summary>
/// Keeps a plan that sells a site from being published while the site takes live payments and the terms its buyers accept
/// are not approved.
/// </summary>
internal sealed class SiteTermsPublishHandler : ContentHandlerBase
{
    private readonly Lazy<SoldSiteTerms> _terms;
    private readonly IUpdateModelAccessor _updateModelAccessor;

    internal readonly IStringLocalizer S;

    public SiteTermsPublishHandler(
        Lazy<SoldSiteTerms> terms,
        IUpdateModelAccessor updateModelAccessor,
        IStringLocalizer<SiteTermsPublishHandler> stringLocalizer)
    {
        _terms = terms;
        _updateModelAccessor = updateModelAccessor;
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public override async Task PublishingAsync(PublishContentContext context)
    {
        if (!context.ContentItem.Has<TenantOnboardingPart>() || !_terms.Value.TakesLivePayments() || await _terms.Value.AreApprovedAsync())
        {
            return;
        }

        context.Cancel = true;
        _updateModelAccessor.ModelUpdater?.ModelState.AddModelError(string.Empty, S["Live payments are on, and the terms that buyers of a site accept are not approved. Approve them under Content, Waivers, or save a draft."]);
    }
}
