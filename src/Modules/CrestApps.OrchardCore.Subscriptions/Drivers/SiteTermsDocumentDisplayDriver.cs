using System.Security.Claims;
using CrestApps.Core;
using CrestApps.OrchardCore.Subscriptions.Core.Models;
using CrestApps.OrchardCore.Subscriptions.Core.Services;
using CrestApps.OrchardCore.Subscriptions.ViewModels;
using CrestApps.OrchardCore.Waivers.Models;
using Microsoft.AspNetCore.Http;
using OrchardCore;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Shapes;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Subscriptions.Drivers;

/// <summary>
/// On a waiver document: whether the people who buy a site accept it, and whether its text is approved for live sales.
/// </summary>
internal sealed class SiteTermsDocumentDisplayDriver : DisplayDriver<WaiverDocument>
{
    private static readonly LocalizationSource _source = LocalizationSource.Create<SiteTermsDocumentDisplayDriver>("Site sales");

    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly IClock _clock;

    public SiteTermsDocumentDisplayDriver(
        IHttpContextAccessor httpContextAccessor,
        IClock clock)
    {
        _httpContextAccessor = httpContextAccessor;
        _clock = clock;
    }

    /// <inheritdoc/>
    public override IDisplayResult Display(WaiverDocument document, BuildDisplayContext context)
    {
        if (context.DisplayType is not OrchardCoreConstants.DisplayType.SummaryAdmin and not OrchardCoreConstants.DisplayType.SummaryAdminGrid ||
            !document.TryGet<SiteTermsMetadata>(out var metadata) ||
            !metadata.AskBuyers)
        {
            return null;
        }

        return Initialize<SiteTermsDocumentViewModel>("WaiverDocument_SiteTerms_SummaryAdmin", model =>
        {
            model.AskBuyers = true;
            model.IsApproved = SoldSiteTerms.IsApproved(document);
        })
            .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Tags:10")
            .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Status:10");
    }

    /// <inheritdoc/>
    public override IDisplayResult Edit(WaiverDocument document, BuildEditorContext context)
        => Initialize<SiteTermsDocumentViewModel>("SiteTermsDocument_Edit", model =>
        {
            model.AskBuyers = document.TryGet<SiteTermsMetadata>(out var metadata) && metadata.AskBuyers;
            model.IsApproved = SoldSiteTerms.IsApproved(document);
        }).Location(l => l.Zone("Content", "1").Card(_source, "35"));

    /// <inheritdoc/>
    public override async Task<IDisplayResult> UpdateAsync(WaiverDocument document, UpdateEditorContext context)
    {
        var model = new SiteTermsDocumentViewModel();

        await context.Updater.TryUpdateModelAsync(model, Prefix);

        if (!document.TryGet<SiteTermsMetadata>(out var metadata))
        {
            metadata = new SiteTermsMetadata();
        }

        metadata.AskBuyers = model.AskBuyers;

        // The text was saved first, so this is the version the person who ticked the box saw.
        var version = model.AskBuyers && model.IsApproved ? document.GetCurrentVersion()?.Number : null;

        if (metadata.ApprovedVersion != version)
        {
            metadata.ApprovedVersion = version;
            metadata.ApprovedUtc = version is null ? null : _clock.UtcNow;
            metadata.ApprovedByUserId = version is null ? null : _httpContextAccessor.HttpContext?.User.FindFirstValue(ClaimTypes.NameIdentifier);
        }

        document.Put(metadata);

        return Edit(document, context);
    }
}
