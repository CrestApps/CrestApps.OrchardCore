using CrestApps.OrchardCore.Seo.Models;
using CrestApps.OrchardCore.Seo.Services;
using CrestApps.OrchardCore.Seo.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Localization;
using OrchardCore.DisplayManagement.Entities;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Localization;
using OrchardCore.Mvc.ModelBinding;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.Seo.Drivers;

/// <summary>
/// Settings › Search › Search Engine Optimization › Advanced SEO, 'IndexNow' tab: whether changed pages are sent to
/// the IndexNow search engines, with the key and the endpoint.
/// </summary>
internal sealed class IndexNowSettingsDisplayDriver : SiteDisplayDriver<IndexNowSettings>
{
    private static readonly LocalizationSource _tab = LocalizationSource.Create<IndexNowSettingsDisplayDriver>("IndexNow");

    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly IAuthorizationService _authorizationService;
    private readonly ContentItemUrlResolver _urlResolver;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="IndexNowSettingsDisplayDriver"/> class.
    /// </summary>
    /// <param name="httpContextAccessor">The HTTP context accessor.</param>
    /// <param name="authorizationService">The authorization service.</param>
    /// <param name="urlResolver">The URL resolver, for the key file's address.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public IndexNowSettingsDisplayDriver(
        IHttpContextAccessor httpContextAccessor,
        IAuthorizationService authorizationService,
        ContentItemUrlResolver urlResolver,
        IStringLocalizer<IndexNowSettingsDisplayDriver> stringLocalizer)
    {
        _httpContextAccessor = httpContextAccessor;
        _authorizationService = authorizationService;
        _urlResolver = urlResolver;
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    protected override string SettingsGroupId
        => StructuredDataConstants.SettingsGroupId;

    /// <inheritdoc/>
    public override IDisplayResult Edit(ISite site, IndexNowSettings settings, BuildEditorContext context)
        => Initialize<IndexNowSettingsViewModel>("IndexNowSettings_Edit", async model =>
        {
            model.Enabled = settings.Enabled;
            model.Key = settings.Key;
            model.Endpoint = string.IsNullOrEmpty(settings.Endpoint) ? IndexNowSettings.DefaultEndpoint : settings.Endpoint;
            model.Endpoints = IndexNowSettings.KnownEndpoints.Contains(model.Endpoint)
                ? IndexNowSettings.KnownEndpoints
                : [.. IndexNowSettings.KnownEndpoints, model.Endpoint];

            var baseUrl = await _urlResolver.GetBaseUrlAsync();

            // The key file is served only while IndexNow is on (IndexNowKeyMiddleware): while it is off the link would give a not-found page.
            if (settings.Enabled && !string.IsNullOrEmpty(baseUrl) && IndexNowSettings.IsValidKey(settings.Key))
            {
                model.KeyFileUrl = $"{baseUrl.TrimEnd('/')}/{settings.Key}.txt";
            }

            model.PublicSite = Uri.TryCreate(baseUrl, UriKind.Absolute, out var uri) && !uri.IsLoopback;
        })
            .Location(l => l.Zone("Content", "5").Tab(_tab, "5"))
            .RenderWhen(AuthorizeAsync)
            .OnGroup(SettingsGroupId);

    /// <inheritdoc/>
    public override async Task<IDisplayResult> UpdateAsync(ISite site, IndexNowSettings settings, UpdateEditorContext context)
    {
        if (!await AuthorizeAsync())
        {
            return null;
        }

        var model = new IndexNowSettingsViewModel();

        await context.Updater.TryUpdateModelAsync(model, Prefix);

        var key = model.Key?.Trim();
        var endpoint = model.Endpoint?.Trim();

        if (string.IsNullOrEmpty(key) || model.NewKey)
        {
            key = model.Enabled || !string.IsNullOrEmpty(settings.Key) || model.NewKey ? IndexNowSettings.NewKey() : null;
        }

        if (key is not null && !IndexNowSettings.IsValidKey(key))
        {
            context.Updater.ModelState.AddModelError(Prefix, nameof(model.Key), S["The key must be 8 to 128 letters, digits and dashes."]);
        }

        if (string.IsNullOrEmpty(endpoint))
        {
            endpoint = IndexNowSettings.DefaultEndpoint;
        }

        if (!IndexNowSettings.IsValidEndpoint(endpoint))
        {
            context.Updater.ModelState.AddModelError(Prefix, nameof(model.Endpoint), S["The endpoint must be an HTTPS address."]);
        }

        settings.Enabled = model.Enabled;
        settings.Key = key;
        settings.Endpoint = endpoint;

        return Edit(site, settings, context);
    }

    private Task<bool> AuthorizeAsync()
        => _authorizationService.AuthorizeAsync(_httpContextAccessor.HttpContext?.User, AdvancedSeoPermissionsProvider.ManageAdvancedSeoSettings);
}
