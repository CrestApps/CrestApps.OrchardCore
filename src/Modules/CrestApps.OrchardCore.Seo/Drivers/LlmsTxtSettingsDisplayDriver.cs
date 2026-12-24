using CrestApps.OrchardCore.Seo.Endpoints;
using CrestApps.OrchardCore.Seo.LlmsTxt;
using CrestApps.OrchardCore.Seo.Models;
using CrestApps.OrchardCore.Seo.Services;
using CrestApps.OrchardCore.Seo.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging;
using OrchardCore.ContentManagement.Metadata;
using OrchardCore.DisplayManagement.Entities;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Environment.Cache;
using OrchardCore.Localization;
using OrchardCore.Modules;
using OrchardCore.Modules.FileProviders;
using OrchardCore.Mvc.ModelBinding;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.Seo.Drivers;

/// <summary>
/// Settings › Search › Search Engine Optimization › Advanced SEO, 'llms.txt' tab: the files and Markdown pages offered
/// to AI agents.
/// </summary>
internal sealed class LlmsTxtSettingsDisplayDriver : SiteDisplayDriver<LlmsTxtSettings>
{
    private static readonly LocalizationSource _tab = LocalizationSource.Create<LlmsTxtSettingsDisplayDriver>("llms.txt");
    private static readonly LocalizationSource _filesCard = LocalizationSource.Create<LlmsTxtSettingsDisplayDriver>("Files");
    private static readonly LocalizationSource _contentCard = LocalizationSource.Create<LlmsTxtSettingsDisplayDriver>("Content");
    private static readonly LocalizationSource _limitsCard = LocalizationSource.Create<LlmsTxtSettingsDisplayDriver>("Limits");
    private static readonly LocalizationSource _previewCard = LocalizationSource.Create<LlmsTxtSettingsDisplayDriver>("Preview");

    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly IAuthorizationService _authorizationService;
    private readonly IContentDefinitionManager _contentDefinitionManager;
    private readonly LlmsTxtService _llmsTxtService;
    private readonly IStaticFileProvider _staticFileProvider;
    private readonly ISignal _signal;
    private readonly ILogger _logger;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="LlmsTxtSettingsDisplayDriver"/> class.
    /// </summary>
    /// <param name="httpContextAccessor">The HTTP context accessor.</param>
    /// <param name="authorizationService">The authorization service.</param>
    /// <param name="contentDefinitionManager">The content definition manager, which lists the content types.</param>
    /// <param name="llmsTxtService">The llms.txt service, which builds the preview.</param>
    /// <param name="staticFileProvider">The static file provider, which may hold a physical <c>llms.txt</c>.</param>
    /// <param name="signal">The signal that empties the llms.txt cache.</param>
    /// <param name="logger">The logger.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public LlmsTxtSettingsDisplayDriver(
        IHttpContextAccessor httpContextAccessor,
        IAuthorizationService authorizationService,
        IContentDefinitionManager contentDefinitionManager,
        LlmsTxtService llmsTxtService,
        IStaticFileProvider staticFileProvider,
        ISignal signal,
        ILogger<LlmsTxtSettingsDisplayDriver> logger,
        IStringLocalizer<LlmsTxtSettingsDisplayDriver> stringLocalizer)
    {
        _httpContextAccessor = httpContextAccessor;
        _authorizationService = authorizationService;
        _contentDefinitionManager = contentDefinitionManager;
        _llmsTxtService = llmsTxtService;
        _staticFileProvider = staticFileProvider;
        _signal = signal;
        _logger = logger;
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    protected override string SettingsGroupId
        => StructuredDataConstants.SettingsGroupId;

    /// <inheritdoc/>
    public override IDisplayResult Edit(ISite site, LlmsTxtSettings settings, BuildEditorContext context)
        => Combine(
            Initialize<LlmsTxtSettingsViewModel>("LlmsTxtSettingsFiles_Edit", model => Populate(model, settings))
                .Location(l => l.Zone("Content", "2").Tab(_tab, "2").Card(_filesCard, "10"))
                .RenderWhen(AuthorizeAsync)
                .OnGroup(SettingsGroupId),
            Initialize<LlmsTxtSettingsViewModel>("LlmsTxtSettingsContent_Edit", async model =>
            {
                Populate(model, settings);
                model.AvailableContentTypes = await GetContentTypesAsync();
            })
                .Location(l => l.Zone("Content", "2").Tab(_tab, "2").Card(_contentCard, "20"))
                .RenderWhen(AuthorizeAsync)
                .OnGroup(SettingsGroupId),
            Initialize<LlmsTxtSettingsViewModel>("LlmsTxtSettingsLimits_Edit", model => Populate(model, settings))
                .Location(l => l.Zone("Content", "2").Tab(_tab, "2").Card(_limitsCard, "30"))
                .RenderWhen(AuthorizeAsync)
                .OnGroup(SettingsGroupId),
            Initialize<LlmsTxtSettingsViewModel>("LlmsTxtSettingsPreview_Edit", async model =>
            {
                Populate(model, settings);
                model.FileOverrides = _staticFileProvider.GetFileInfo(LlmsTxtEndpoints.IndexFileName).Exists;

                try
                {
                    model.Preview = await _llmsTxtService.BuildAsync(LlmsTxtVariant.Index, settings);
                }
                catch (Exception ex) when (!ex.IsFatal())
                {
                    _logger.LogWarning(ex, "The llms.txt preview could not be built.");
                }
            })
                .Location(l => l.Zone("Content", "2").Tab(_tab, "2").Card(_previewCard, "40"))
                .RenderWhen(AuthorizeAsync)
                .OnGroup(SettingsGroupId));

    /// <inheritdoc/>
    public override async Task<IDisplayResult> UpdateAsync(ISite site, LlmsTxtSettings settings, UpdateEditorContext context)
    {
        if (!await AuthorizeAsync())
        {
            return null;
        }

        var model = new LlmsTxtSettingsViewModel();

        await context.Updater.TryUpdateModelAsync(model, Prefix);

        var known = (await GetContentTypesAsync()).Select(item => item.Value).ToHashSet(StringComparer.Ordinal);

        settings.Enabled = model.Enabled;
        settings.FullEnabled = model.FullEnabled;
        settings.MarkdownPagesEnabled = model.MarkdownPagesEnabled;
        settings.AdvertiseMarkdown = model.AdvertiseMarkdown;
        settings.Title = model.Title?.Trim();
        settings.Summary = model.Summary?.Trim();
        settings.Details = model.Details?.Trim();
        settings.KeyLinksTitle = model.KeyLinksTitle?.Trim();
        settings.KeyLinks = model.KeyLinks?.Trim();
        settings.ContentTypes = (model.ContentTypes ?? []).Where(known.Contains).Distinct(StringComparer.Ordinal).ToArray();
        settings.OptionalContentTypes = (model.OptionalContentTypes ?? []).Where(type => known.Contains(type) && !settings.ContentTypes.Contains(type)).Distinct(StringComparer.Ordinal).ToArray();
        settings.ItemsPerType = Math.Clamp(model.ItemsPerType, 1, LlmsTxtSettings.MaxItemsPerType);
        settings.FullMaxItems = Math.Clamp(model.FullMaxItems, 1, 5000);
        settings.FullMaxKilobytes = Math.Clamp(model.FullMaxKilobytes, 16, 20 * 1024);
        settings.CacheMinutes = Math.Clamp(model.CacheMinutes, 1, 24 * 60);

        if (!string.IsNullOrWhiteSpace(model.KeyLinks) && !LlmsTxtWriter.ParseLinks(model.KeyLinks).Any())
        {
            context.Updater.ModelState.AddModelError(Prefix, nameof(model.KeyLinks), S["Write each key link as [Title](/path) or [Title](/path): notes, one per line."]);
        }

        _signal.DeferredSignalToken(LlmsTxtService.CacheSignal);

        return Edit(site, settings, context);
    }

    private static void Populate(LlmsTxtSettingsViewModel model, LlmsTxtSettings settings)
    {
        model.Enabled = settings.Enabled;
        model.FullEnabled = settings.FullEnabled;
        model.MarkdownPagesEnabled = settings.MarkdownPagesEnabled;
        model.AdvertiseMarkdown = settings.AdvertiseMarkdown;
        model.Title = settings.Title;
        model.Summary = settings.Summary;
        model.Details = settings.Details;
        model.KeyLinksTitle = settings.KeyLinksTitle;
        model.KeyLinks = settings.KeyLinks;
        model.ContentTypes = settings.ContentTypes ?? [];
        model.OptionalContentTypes = settings.OptionalContentTypes ?? [];
        model.ItemsPerType = settings.ItemsPerType;
        model.FullMaxItems = settings.FullMaxItems;
        model.FullMaxKilobytes = settings.FullMaxKilobytes;
        model.CacheMinutes = settings.CacheMinutes;
    }

    /// <summary>
    /// Lists the content types whose items have pages of their own.
    /// </summary>
    private async Task<IList<SelectListItem>> GetContentTypesAsync()
        => (await _contentDefinitionManager.ListPageTypesAsync())
            .OrderBy(type => type.DisplayName, StringComparer.CurrentCultureIgnoreCase)
            .Select(type => new SelectListItem(type.DisplayName, type.Name))
            .ToList();

    private Task<bool> AuthorizeAsync()
        => _authorizationService.AuthorizeAsync(_httpContextAccessor.HttpContext?.User, AdvancedSeoPermissionsProvider.ManageAdvancedSeoSettings);
}
