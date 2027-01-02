# CrestApps Orchard Core Theme Designer

Several looks for one site: named appearance profiles of templates, stylesheets and scripts, and optionally widgets, previewed before anyone else sees them and published as a whole.

## Features

| Feature | Id | What it adds |
| --- | --- | --- |
| Theme Designer | `CrestApps.OrchardCore.ThemeDesigner` | Appearance profiles, such as Standard and Holiday. At most one is published; each person can preview another. Every publish and every save is kept, so a profile or a single item can be taken back. |
| Theme Designer Layers | `CrestApps.OrchardCore.ThemeDesigner.Layers` | Widgets in a profile, listed with its other items by zone and order, a page for the site's layers, which every profile shares, and a page for the site's list of zones. |

Theme Designer depends on `OrchardCore.Templates.Core`, `OrchardCore.AdminTemplates.Core`, `OrchardCore.Templates.Assisted.Core` and `CrestApps.OrchardCore.SiteResources.Core`, which have no admin pages of their own for templates or resources, so it adds no other menu for them. Theme Designer Layers adds `OrchardCore.Layers.Core`, which keeps and renders layers and has no pages either. Orchard Core has the core template features since OrchardCMS/OrchardCore#20563, and the core of Layers and the rule editor used here since OrchardCMS/OrchardCore#20572.

## Admin

- **Design > Appearance and styling**: the profiles. Add, duplicate, rename, preview, publish, unpublish and delete them, and restore an earlier published version.
- A profile's page: its front-end and admin templates, stylesheets and scripts, and what the site has of its own underneath. **Add** opens a dialog of the kinds of items; a template can start from a theme's or feature's own file.
- With Theme Designer Layers on, the profile's page also has its widgets, with their zone, order and layer.
- **Design > Layers**, with Theme Designer Layers on: the site's layers with their conditions and what uses them. A change applies at once, without publishing.

## Starter designs

**Add profile** offers three finished designs, **Hearth**, **Meridian** and **Marquee**, that draw the whole site from colors, fonts, texts and the content types to show on the home page. They read the fields of any content type, work on phones, and request nothing from another site. A design can also be applied to a profile that exists; what it replaces stays in each item's history.

## Recipes and deployment

The `AppearanceProfiles` recipe step and the **Appearance profiles** deployment step carry the profiles, and add the layers of their widgets the receiving site doesn't have.

## AI

With Orchard Core AI Agent on, the **Theme design** tools read the active themes' shapes and sources, see which template drew each part of a page, and change the profile the user works on, and the **Theme Designer Agent** profile template bundles the design tools for the admin chat widget. The agent can't publish or discard; the user publishes the profile, or asks the **Site structure agent** to, which asks for approval.

## Extending

- Add a starter design as a folder of `.liquid`, `.css` and `design.json` files with `ThemeStarterDesignOptions.AddFolder`, or implement `IThemeStarterDesignProvider`. Apply one from code with `IThemeStarterDesignManager`.
- Add a kind of item with `ThemeProfileItemOptions.AddSource`, a `DisplayDriver<ThemeProfileItem>` and, to check or react to changes, an `IThemeProfileItemHandler`.
- Inject `IThemeProfileManager` and `IThemeProfileItemManager` to read or change profiles (every call checks the owning module's permission), `IThemeProfilePublisher` to publish and restore them, `IThemeProfileContext` for the profile the current page is rendered with, `IThemeShapeExplorer` for the active themes, their shape bindings and template sources, and `IThemeFileTemplates` for the template files of every theme and feature.

## Documentation

- User Manual: [Theme Designer](../../CrestApps.Docs/docs/user-manual/administration/theme-designer.md)
- Technical Manual: [Theme Designer](../../CrestApps.Docs/docs/modules/theme-designer.md)
