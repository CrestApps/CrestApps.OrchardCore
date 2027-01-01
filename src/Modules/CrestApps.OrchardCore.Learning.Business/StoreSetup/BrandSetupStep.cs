using CrestApps.Core.Services;
using CrestApps.OrchardCore.Commerce;
using CrestApps.OrchardCore.Theming;
using CrestApps.OrchardCore.Theming.Core.Services;
using CrestApps.OrchardCore.Theming.Models;
using CrestApps.OrchardCore.Theming.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Localization;
using OrchardCore.Entities;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.Learning.Business.StoreSetup;

/// <summary>
/// The setup guide's brand: the site's logo and its color scheme. It is done once the site has a logo, or a default scheme
/// other than the one it came with.
/// </summary>
internal sealed class BrandSetupStep : IStoreSetupStep
{
    private const string LogoField = "logo";
    private const string SchemeField = "scheme";

    private readonly IThemeSchemeService _schemes;
    private readonly INamedCatalogManager<ThemeScheme> _schemeManager;
    private readonly ThemeLogoStore _logos;
    private readonly ISiteService _siteService;
    private readonly IAuthorizationService _authorizationService;
    private readonly LinkGenerator _linkGenerator;
    private readonly IHttpContextAccessor _httpContextAccessor;

    internal readonly IStringLocalizer S;

    public BrandSetupStep(
        IThemeSchemeService schemes,
        INamedCatalogManager<ThemeScheme> schemeManager,
        ThemeLogoStore logos,
        ISiteService siteService,
        IAuthorizationService authorizationService,
        LinkGenerator linkGenerator,
        IHttpContextAccessor httpContextAccessor,
        IStringLocalizer<BrandSetupStep> stringLocalizer)
    {
        _schemes = schemes;
        _schemeManager = schemeManager;
        _logos = logos;
        _siteService = siteService;
        _authorizationService = authorizationService;
        _linkGenerator = linkGenerator;
        _httpContextAccessor = httpContextAccessor;
        S = stringLocalizer;
    }

    public string Name
        => "brand";

    public int Order
        => 15;

    public async Task<StoreSetupStepDescription> DescribeAsync(CancellationToken cancellationToken = default)
    {
        var settings = await _siteService.GetSettingsAsync<ThemeBrandingSettings>();
        var schemes = await _schemes.ListAsync();
        var current = await _schemes.GetDefaultAsync();
        var hasLogo = !string.IsNullOrWhiteSpace(settings.LogoPath);
        var hasScheme = current is not null && !string.Equals(current.Name, ThemingConstants.ShippedDefaultScheme, StringComparison.Ordinal);

        return new StoreSetupStepDescription
        {
            Title = S["Your logo and colors"],
            Description = S["They're on every page people see. You can add a logo for dark mode and colors of your own later."],
            IsDone = hasLogo || hasScheme,
            Status = (hasLogo, hasScheme) switch
            {
                (true, true) => S["Your logo is in the header, with the '{0}' colors.", current.Name],
                (true, false) => S["Your logo is in the header."],
                (false, true) => S["Your site uses the '{0}' colors.", current.Name],
                _ => null,
            },
            Url = _linkGenerator.GetPathByName(_httpContextAccessor.HttpContext, "AdminSettings", new { groupId = ThemingConstants.SettingsGroupId }),
            UrlText = S["Site theme settings"],
            ActionText = S["Save your brand"],
            Fields =
            [
                new StoreSetupField { Name = LogoField, Label = S["Logo"], Type = "file", Accept = ThemeLogoStore.AcceptedExtensions, Hint = S["A JPEG, PNG, GIF or WebP picture of at most {0} KB.", ThemeLogoStore.MaxBytes / 1024] },
                new StoreSetupField
                {
                    Name = SchemeField,
                    Label = S["Colors"],
                    Type = "select",
                    Value = current?.ItemId,
                    Required = true,
                    Options = [.. schemes.Select(scheme => new KeyValuePair<string, string>(scheme.ItemId, scheme.Name))],
                },
            ],
        };
    }

    public async Task<StoreSetupActionResult> RunAsync(StoreSetupActionContext context, CancellationToken cancellationToken = default)
    {
        if (!await _authorizationService.AuthorizeAsync(context.User, ThemingPermissions.ManageSiteTheme))
        {
            return StoreSetupActionResult.Failure(S["You don't have permission to change the site's theme."]);
        }

        var logo = context.GetFile(LogoField);
        var scheme = context.GetValue(SchemeField) is { } schemeId ? await _schemeManager.FindByIdAsync(schemeId, cancellationToken) : null;
        var changesScheme = scheme is { IsDefault: false };

        if (logo is null && !changesScheme)
        {
            return StoreSetupActionResult.Failure(S["Choose a logo or other colors, or skip this step."]);
        }

        if (logo is not null && await SaveLogoAsync(logo) is { } refusal)
        {
            return StoreSetupActionResult.Failure(refusal);
        }

        if (changesScheme)
        {
            scheme.IsDefault = true;
            await _schemeManager.UpdateAsync(scheme, cancellationToken: cancellationToken);
        }

        return StoreSetupActionResult.Success(S["Your brand is saved. Open your site to see it."]);
    }

    private async Task<LocalizedString> SaveLogoAsync(StoreSetupFile logo)
    {
        if (logo.Length > ThemeLogoStore.MaxBytes)
        {
            return S["The logo can be at most {0} KB.", ThemeLogoStore.MaxBytes / 1024];
        }

        string path;

        await using (var content = logo.OpenReadStream())
        {
            path = await _logos.SaveAsync(content, logo.FileName);
        }

        if (path is null)
        {
            return S["The logo must be a JPEG, PNG, GIF or WebP picture."];
        }

        var site = await _siteService.LoadSiteSettingsAsync();
        var settings = site.GetOrCreate<ThemeBrandingSettings>();
        var previous = settings.LogoPath;

        settings.LogoPath = path;
        settings.ShowLogo = true;
        site.Put(settings);
        await _siteService.UpdateSiteSettingsAsync(site);

        if (previous != settings.DarkLogoPath)
        {
            await _logos.DeleteAsync(previous);
        }

        return null;
    }
}
