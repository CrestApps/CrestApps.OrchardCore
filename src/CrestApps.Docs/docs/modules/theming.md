---
sidebar_label: CrestApps Theme
title: CrestApps Theme and Theming
description: The default front-end theme of the CrestApps modules, and the module behind its color schemes, scheme picker and logo.
user_manual:
  - user-manual/administration/site-theme
---

| | |
| --- | --- |
| **Theme** | CrestApps Theme (`CrestApps.OrchardCore.CrestAppsTheme`) |
| **Feature Name** | Theming (dependency only) |
| **Feature ID** | `CrestApps.OrchardCore.Theming` |

The **CrestApps Theme** is the default front-end theme of the CrestApps modules: a new module that has front-end pages is built and tested in it. It is based on Orchard Core's `TheTheme`, so TheTheme's shapes and templates carry over, and adds color schemes an administrator sets up, a scheme picker for visitors, and an uploaded logo.

Everything an administrator sets up belongs to the **Theming** module rather than to the theme. Orchard Core finds the views of a theme only while that theme draws the page, so admin screens can't live in a front-end theme. It also means another theme can use the same schemes and logo.

How administrators use it is described in the User Manual: [Site theme](../user-manual/administration/site-theme.md).

## Color schemes

A scheme is a `ThemeScheme` record in a cached document. It needs four colors: `Primary`, `Deep`, `Ink` and `Accent`. Everything else is optional and worked out from them. Text, links, Bootstrap's status colors (`text-danger`, `text-success` and so on) and the borders of fields are deepened or lightened until they reach the contrast of WCAG 2.2 AA, whatever colors are picked.

The site starts with seven schemes: Gray (the default), Blue, Ocean, Forest, Plum, Sunset and Graphite. Exactly one scheme is the default. It can't be deleted; making another scheme the default frees it.

The layout puts the current scheme on `<html>`:

```html
<html data-bs-theme="light" data-cs-scheme="4x0…">
```

A visitor's pick is kept in the `{tenant}-site-theme-scheme` cookie, so the server writes the page in it. The pick is ignored when the scheme is gone or when only one scheme is left. The light, dark or auto mode is Orchard Core's own `ThemeTogglerService`.

### The stylesheet

`/theming/schemes.css` holds the values of every scheme as `--cs-*` custom properties, for light and dark mode. Its address carries a version that changes with the schemes, so browsers keep it for a year. The theme's `Assets/scss/theme.scss` applies those values to Bootstrap's variables.

Front-end views should use Bootstrap's classes and variables (`btn-primary`, `text-body-secondary`, `var(--bs-border-color)`), which follow the scheme in this theme and still work in any other Bootstrap theme. The main `--cs-*` values are there for a theme's own styles:

| Values | Used for |
| --- | --- |
| `--cs-primary`, `--cs-primary-hover`, `--cs-primary-active`, `--cs-on-primary` | Buttons and what is selected |
| `--cs-link`, `--cs-link-hover` | Links |
| `--cs-page`, `--cs-surface`, `--cs-card`, `--cs-surface-muted` | The page and what sits on it |
| `--cs-text`, `--cs-heading`, `--cs-muted` | Text |
| `--cs-border`, `--cs-control-border` | Lines and the borders of fields |
| `--cs-navbar-bg`, `--cs-navbar-text`, `--cs-navbar-strong`, `--cs-navbar-border` | The navigation bar |
| `--cs-font-family`, `--cs-heading-font-family`, `--cs-font-scale`, `--cs-radius-scale`, `--cs-density`, `--cs-content-width` | Typography and shape |

## Logo and site name

`ThemeBrandingSettings` holds `ShowSiteName` and `ShowLogo`, both `true` by default, and `LogoPath` and `DarkLogoPath`, paths in the media library. `DarkLogoPath` is shown in dark mode; when only one of the two is set, it is shown in both modes. The header writes both as lazy pictures and hides the one of the other mode, so a browser downloads it only when the visitor switches. An uploaded logo is a JPEG, PNG, GIF or WebP picture of at most 1 MB, checked by its bytes and saved under `site-theme/`. SVG is not accepted, because it can carry scripts. The name is shown whenever there is no logo to show, so the header always has a link home.

The theme's `Branding` shape shows them. A template or a theme that replaces `Branding` takes over, and the settings then have no effect unless it reads `IThemeBrandingService`.

## Add your own settings

The page behind the **Settings** button of the theme, in **Design** → **Themes**, is an ordinary group of Orchard Core's site settings, and every setting on it is a shape. A module or a theme adds its own with a site display driver for the group `ThemingConstants.SettingsGroupId` (`site-theme`):

```csharp
public sealed class ContosoFooterSettingsDisplayDriver : SiteDisplayDriver<ContosoFooterSettings>
{
    private static readonly LocalizationSource _footerSource = LocalizationSource.Create<ContosoFooterSettingsDisplayDriver>("Footer");

    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly IAuthorizationService _authorizationService;

    public ContosoFooterSettingsDisplayDriver(IHttpContextAccessor httpContextAccessor, IAuthorizationService authorizationService)
    {
        _httpContextAccessor = httpContextAccessor;
        _authorizationService = authorizationService;
    }

    protected override string SettingsGroupId
        => ThemingConstants.SettingsGroupId;

    public override IDisplayResult Edit(ISite site, ContosoFooterSettings settings, BuildEditorContext context)
        => Initialize<ContosoFooterSettingsViewModel>("ContosoFooterSettings_Edit", model => model.Text = settings.Text)
            .Location(l => l.Zone("Content", "3").Card(_footerSource, "30"))
            .RenderWhen(AuthorizeAsync)
            .OnGroup(SettingsGroupId);

    public override async Task<IDisplayResult> UpdateAsync(ISite site, ContosoFooterSettings settings, UpdateEditorContext context)
    {
        if (!await AuthorizeAsync())
        {
            return null;
        }

        var model = new ContosoFooterSettingsViewModel();

        await context.Updater.TryUpdateModelAsync(model, Prefix);

        settings.Text = model.Text;

        return Edit(site, settings, context);
    }

    private Task<bool> AuthorizeAsync()
        => _authorizationService.AuthorizeAsync(_httpContextAccessor.HttpContext?.User, ThemingPermissions.ManageSiteTheme);
}
```

Register it with `services.AddSiteDisplayDriver<ContosoFooterSettingsDisplayDriver>()` and add the view `ContosoFooterSettings.Edit.cshtml`. Keep the permission check in the driver: the page also opens for anyone with Orchard Core's `ManageSettings` permission, who may not have `ManageSiteTheme`. The settings are saved together with the others.

The **Logo** card is at position `10` and the **Site name** card at `20`. Their shapes are `ThemeBrandingLogo_Edit` and `ThemeBrandingSiteName_Edit`, which a `placement.json` can move or hide.

A theme's views and drivers work in the admin only when the theme is the admin theme too, so put the driver and its view in a module your theme depends on.

## Use it in your own theme

Make the CrestApps Theme your base theme, and override only the shapes you want to change:

```csharp
[assembly: Theme(
    Name = "Contoso",
    BaseTheme = "CrestApps.OrchardCore.CrestAppsTheme")]
```

A theme that is not based on it can depend on `ThemingConstants.Features.Area` and use the contracts of `CrestApps.OrchardCore.Theming.Abstractions`:

| Contract | Use it for |
| --- | --- |
| `IThemeSchemeService` | The schemes, the default and the current one, and the address of the stylesheet |
| `IThemeBrandingService` | The site name and the addresses of the logo and of its dark mode version, after the settings |
| `ThemeSchemePicker` shape | The scheme items of a dropdown menu. It renders nothing when there is a single scheme |

A theme that depends on the feature gets **Schemes** and **Settings** buttons on its card under **Design** → **Themes**.

## Recipe support

The `ThemeSchemes` step adds or updates schemes. A scheme without an `ItemId` updates the one with the same name:

```json
{
  "steps": [
    {
      "name": "ThemeSchemes",
      "Schemes": [
        {
          "Name": "Contoso",
          "IsDefault": true,
          "Primary": "#7b2d8b",
          "Deep": "#3b1444",
          "Ink": "#1d0a22",
          "Accent": "#c77dff",
          "RadiusScale": 0.5
        }
      ]
    },
    {
      "name": "Settings",
      "ThemeBrandingSettings": {
        "ShowSiteName": false,
        "ShowLogo": true,
        "LogoPath": "images/logo.png",
        "DarkLogoPath": "images/logo-dark.png"
      }
    },
    {
      "name": "Themes",
      "Site": "CrestApps.OrchardCore.CrestAppsTheme"
    }
  ]
}
```

Two deployment steps export them: **Color schemes of the site theme** for every scheme, and **Site theme settings** for `ThemeBrandingSettings`. The second exports the path of the logo and not the picture, so add the **Media** step with that file when the other site doesn't have it.

## Permissions

`ManageSiteTheme` (*Manage the site's color schemes and logo*) covers the schemes, the logo and the site name. The **Administrator** role has it by default.
