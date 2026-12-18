using CrestApps.OrchardCore.Seo.Audits;
using CrestApps.OrchardCore.Seo.Models;
using CrestApps.OrchardCore.Seo.Services;
using CrestApps.OrchardCore.Seo.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Display.ContentDisplay;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.Seo.Drivers;

/// <summary>
/// Shows the latest SEO audit of the published page at the top of the editor's SEO tab, with a link to its report.
/// </summary>
internal sealed class SeoAuditContentDriver : ContentDisplayDriver
{
    private readonly SeoAuditService _audits;
    private readonly IAuthorizationService _authorizationService;
    private readonly IHttpContextAccessor _httpContextAccessor;

    /// <summary>
    /// Initializes a new instance of the <see cref="SeoAuditContentDriver"/> class.
    /// </summary>
    /// <param name="audits">The audit service.</param>
    /// <param name="authorizationService">The authorization service.</param>
    /// <param name="httpContextAccessor">The HTTP context accessor.</param>
    public SeoAuditContentDriver(
        SeoAuditService audits,
        IAuthorizationService authorizationService,
        IHttpContextAccessor httpContextAccessor)
    {
        _audits = audits;
        _authorizationService = authorizationService;
        _httpContextAccessor = httpContextAccessor;
    }

    /// <inheritdoc/>
    public override async Task<IDisplayResult> EditAsync(ContentItem contentItem, BuildEditorContext context)
    {
        if (context.IsNew ||
            !await _authorizationService.AuthorizeAsync(_httpContextAccessor.HttpContext?.User, AdvancedSeoPermissionsProvider.ViewSeoReports) ||
            !await _audits.IsAuditedTypeAsync(contentItem.ContentType))
        {
            return null;
        }

        var audit = await _audits.GetAsync(contentItem.ContentItemId);

        return Initialize<SeoAuditSummaryViewModel>("SeoAuditSummary_Edit", model =>
        {
            model.ContentItemId = contentItem.ContentItemId;
            model.Audit = audit;
            model.Published = contentItem.Published || contentItem.Latest && audit?.AuditedUtc is not null;
        }).Location(l => l.Zone("Parts", "0").Tab(CommonLocalizationSources.Seo, "50"));
    }
}
