using CrestApps.OrchardCore.Theming.Core.Services;
using CrestApps.OrchardCore.Theming.Models;
using CrestApps.OrchardCore.Theming.Services;
using CrestApps.OrchardCore.Theming.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.DisplayManagement.Entities;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Entities;
using OrchardCore.Environment.Shell.Scope;
using OrchardCore.Localization;
using OrchardCore.Mvc.ModelBinding;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.Theming.Drivers;

/// <summary>
/// The settings of the site's logo and name in the header of its theme. Each is a shape in a card of its own, so another
/// driver for the same group can put its settings before, between or after them.
/// </summary>
internal sealed class ThemeBrandingSettingsDisplayDriver : SiteDisplayDriver<ThemeBrandingSettings>
{
    private static readonly LocalizationSource _logoSource = LocalizationSource.Create<ThemeBrandingSettingsDisplayDriver>("Logo");
    private static readonly LocalizationSource _siteNameSource = LocalizationSource.Create<ThemeBrandingSettingsDisplayDriver>("Site name");

    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly IAuthorizationService _authorizationService;
    private readonly ThemeLogoStore _logoStore;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="ThemeBrandingSettingsDisplayDriver"/> class.
    /// </summary>
    /// <param name="httpContextAccessor">The HTTP context accessor.</param>
    /// <param name="authorizationService">The authorization service.</param>
    /// <param name="logoStore">The store of the uploaded logo.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public ThemeBrandingSettingsDisplayDriver(
        IHttpContextAccessor httpContextAccessor,
        IAuthorizationService authorizationService,
        ThemeLogoStore logoStore,
        IStringLocalizer<ThemeBrandingSettingsDisplayDriver> stringLocalizer)
    {
        _httpContextAccessor = httpContextAccessor;
        _authorizationService = authorizationService;
        _logoStore = logoStore;
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    protected override string SettingsGroupId
        => ThemingConstants.SettingsGroupId;

    /// <inheritdoc/>
    public override IDisplayResult Edit(ISite site, ThemeBrandingSettings settings, BuildEditorContext context)
    {
        return Combine(
            Initialize<ThemeBrandingSettingsViewModel>("ThemeBrandingLogo_Edit", Populate)
                .Location(l => l.Zone("Content", "1").Card(_logoSource, "10"))
                .RenderWhen(AuthorizeAsync)
                .OnGroup(SettingsGroupId),
            Initialize<ThemeBrandingSettingsViewModel>("ThemeBrandingSiteName_Edit", Populate)
                .Location(l => l.Zone("Content", "2").Card(_siteNameSource, "20"))
                .RenderWhen(AuthorizeAsync)
                .OnGroup(SettingsGroupId));

        void Populate(ThemeBrandingSettingsViewModel model)
        {
            model.ShowSiteName = settings.ShowSiteName;
            model.ShowLogo = settings.ShowLogo;
            model.LogoUrl = _logoStore.GetUrl(settings.LogoPath);
            model.DarkLogoUrl = _logoStore.GetUrl(settings.DarkLogoPath);
            model.SiteName = site.SiteName;
            model.AcceptedExtensions = ThemeLogoStore.AcceptedExtensions;
        }
    }

    /// <inheritdoc/>
    public override async Task<IDisplayResult> UpdateAsync(ISite site, ThemeBrandingSettings settings, UpdateEditorContext context)
    {
        if (!await AuthorizeAsync())
        {
            return null;
        }

        var model = new ThemeBrandingSettingsViewModel();

        await context.Updater.TryUpdateModelAsync(model, Prefix);

        settings.ShowSiteName = model.ShowSiteName;
        settings.ShowLogo = model.ShowLogo;

        settings.LogoPath = await UpdateLogoAsync(settings.LogoPath, model.LogoFile, nameof(model.LogoFile), model.RemoveLogo, context);
        settings.DarkLogoPath = await UpdateLogoAsync(settings.DarkLogoPath, model.DarkLogoFile, nameof(model.DarkLogoFile), model.RemoveDarkLogo, context);

        return Edit(site, settings, context);
    }

    private async Task<string> UpdateLogoAsync(string current, IFormFile file, string fieldName, bool remove, UpdateEditorContext context)
    {
        var path = current;

        if (file is { Length: > 0 })
        {
            if (file.Length > ThemeLogoStore.MaxBytes)
            {
                context.Updater.ModelState.AddModelError(Prefix, fieldName, S["The logo can be at most {0} KB.", ThemeLogoStore.MaxBytes / 1024]);
            }
            else if (await SaveAsync(file) is { } saved)
            {
                path = saved;
            }
            else
            {
                context.Updater.ModelState.AddModelError(Prefix, fieldName, S["The logo must be a JPEG, PNG, GIF or WebP picture."]);
            }
        }
        else if (remove)
        {
            path = null;
        }

        if (path != current)
        {
            DeleteUnusedAfterSaving(current, path);
        }

        return path;
    }

    private async Task<string> SaveAsync(IFormFile file)
    {
        await using var content = file.OpenReadStream();

        return await _logoStore.SaveAsync(content, file.FileName, file.ContentType);
    }

    // The settings are saved only when every driver of the page finds them valid, so which of the two files is no longer
    // used is known once the request is over.
    private static void DeleteUnusedAfterSaving(params string[] paths)
        => ShellScope.AddDeferredTask(async scope =>
        {
            var site = await scope.ServiceProvider.GetRequiredService<ISiteService>().GetSiteSettingsAsync();
            var settings = site.TryGet<ThemeBrandingSettings>(out var stored) ? stored : new ThemeBrandingSettings();
            var store = scope.ServiceProvider.GetRequiredService<ThemeLogoStore>();

            foreach (var path in paths)
            {
                if (path != settings.LogoPath && path != settings.DarkLogoPath)
                {
                    await store.DeleteAsync(path);
                }
            }
        });

    private Task<bool> AuthorizeAsync()
        => _authorizationService.AuthorizeAsync(_httpContextAccessor.HttpContext?.User, ThemingPermissions.ManageSiteTheme);
}
