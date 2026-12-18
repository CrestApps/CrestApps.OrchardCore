using CrestApps.OrchardCore.Seo.Audits;
using CrestApps.OrchardCore.Seo.Models;
using CrestApps.OrchardCore.Seo.Services;
using CrestApps.OrchardCore.Seo.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Rendering;
using OrchardCore.ContentManagement.Metadata;
using OrchardCore.DisplayManagement.Entities;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Localization;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.Seo.Drivers;

/// <summary>
/// Settings › Search › Search Engine Optimization › Advanced SEO, 'Audits' tab: when pages are audited, which checks
/// run, and the thresholds of the content checks.
/// </summary>
internal sealed class SeoAuditSettingsDisplayDriver : SiteDisplayDriver<SeoAuditSettings>
{
    private static readonly LocalizationSource _tab = LocalizationSource.Create<SeoAuditSettingsDisplayDriver>("Audits");
    private static readonly LocalizationSource _scheduleCard = LocalizationSource.Create<SeoAuditSettingsDisplayDriver>("When pages are audited");
    private static readonly LocalizationSource _checksCard = LocalizationSource.Create<SeoAuditSettingsDisplayDriver>("Checks");

    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly IAuthorizationService _authorizationService;
    private readonly IContentDefinitionManager _contentDefinitionManager;
    private readonly SeoAuditService _audits;

    /// <summary>
    /// Initializes a new instance of the <see cref="SeoAuditSettingsDisplayDriver"/> class.
    /// </summary>
    /// <param name="httpContextAccessor">The HTTP context accessor.</param>
    /// <param name="authorizationService">The authorization service.</param>
    /// <param name="contentDefinitionManager">The content definition manager.</param>
    /// <param name="audits">The audit service, which lists the checks.</param>
    public SeoAuditSettingsDisplayDriver(
        IHttpContextAccessor httpContextAccessor,
        IAuthorizationService authorizationService,
        IContentDefinitionManager contentDefinitionManager,
        SeoAuditService audits)
    {
        _httpContextAccessor = httpContextAccessor;
        _authorizationService = authorizationService;
        _contentDefinitionManager = contentDefinitionManager;
        _audits = audits;
    }

    /// <inheritdoc/>
    protected override string SettingsGroupId
        => StructuredDataConstants.SettingsGroupId;

    /// <inheritdoc/>
    public override IDisplayResult Edit(ISite site, SeoAuditSettings settings, BuildEditorContext context)
        => Combine(
            Initialize<SeoAuditSettingsViewModel>("SeoAuditSettingsSchedule_Edit", async model =>
            {
                Populate(model, settings);
                model.AvailableContentTypes = await GetContentTypesAsync();
            })
                .Location(l => l.Zone("Content", "4").Tab(_tab, "4").Card(_scheduleCard, "10"))
                .RenderWhen(AuthorizeAsync)
                .OnGroup(SettingsGroupId),
            Initialize<SeoAuditSettingsViewModel>("SeoAuditSettingsChecks_Edit", model =>
            {
                Populate(model, settings);

                var disabled = new HashSet<string>(settings.DisabledChecks ?? [], StringComparer.Ordinal);

                model.AvailableChecks = _audits.GetAllChecks()
                    .Select(check => new SelectListItem(check.Title, check.Id, !disabled.Contains(check.Id)))
                    .ToList();
            })
                .Location(l => l.Zone("Content", "4").Tab(_tab, "4").Card(_checksCard, "20"))
                .RenderWhen(AuthorizeAsync)
                .OnGroup(SettingsGroupId));

    /// <inheritdoc/>
    public override async Task<IDisplayResult> UpdateAsync(ISite site, SeoAuditSettings settings, UpdateEditorContext context)
    {
        if (!await AuthorizeAsync())
        {
            return null;
        }

        var model = new SeoAuditSettingsViewModel();

        await context.Updater.TryUpdateModelAsync(model, Prefix);

        var types = (await GetContentTypesAsync()).Select(item => item.Value).ToHashSet(StringComparer.Ordinal);
        var enabled = new HashSet<string>(model.EnabledChecks ?? [], StringComparer.Ordinal);

        settings.AuditOnPublish = model.AuditOnPublish;
        settings.ReauditDays = Math.Clamp(model.ReauditDays, 1, 365);
        settings.PagesPerRun = Math.Clamp(model.PagesPerRun, 1, 200);
        settings.ContentTypes = (model.ContentTypes ?? []).Where(types.Contains).Distinct(StringComparer.Ordinal).ToArray();
        settings.DisabledChecks = _audits.GetAllChecks().Select(check => check.Id).Where(id => !enabled.Contains(id)).ToArray();
        settings.MinimumWords = Math.Clamp(model.MinimumWords, 0, 10_000);
        settings.MinimumCornerstoneWords = Math.Clamp(model.MinimumCornerstoneWords, 0, 20_000);
        settings.MaximumSectionWords = Math.Clamp(model.MaximumSectionWords, 50, 5_000);
        settings.MinimumReadingEase = Math.Clamp(model.MinimumReadingEase, 0, 100);

        return Edit(site, settings, context);
    }

    private static void Populate(SeoAuditSettingsViewModel model, SeoAuditSettings settings)
    {
        model.AuditOnPublish = settings.AuditOnPublish;
        model.ReauditDays = settings.ReauditDays;
        model.PagesPerRun = settings.PagesPerRun;
        model.ContentTypes = settings.ContentTypes ?? [];
        model.MinimumWords = settings.MinimumWords;
        model.MinimumCornerstoneWords = settings.MinimumCornerstoneWords;
        model.MaximumSectionWords = settings.MaximumSectionWords;
        model.MinimumReadingEase = settings.MinimumReadingEase;
    }

    private async Task<IList<SelectListItem>> GetContentTypesAsync()
        => (await _contentDefinitionManager.ListPageTypesAsync())
            .OrderBy(type => type.DisplayName, StringComparer.CurrentCultureIgnoreCase)
            .Select(type => new SelectListItem(type.DisplayName, type.Name))
            .ToList();

    private Task<bool> AuthorizeAsync()
        => _authorizationService.AuthorizeAsync(_httpContextAccessor.HttpContext?.User, AdvancedSeoPermissionsProvider.ManageAdvancedSeoSettings);
}
