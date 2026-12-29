# CrestApps Orchard Core Theme Designer

Several looks for one site: named appearance profiles of templates, stylesheets, scripts and widgets, previewed before anyone else sees them and published as a whole.

## Features

| Feature | Id | What it adds |
| --- | --- | --- |
| Theme Designer | `CrestApps.OrchardCore.ThemeDesigner` | Appearance profiles, such as Standard and Holiday. At most one is published; each person can preview another. Every publish and every save is kept, so a profile or a single item can be taken back. |

The feature depends on `OrchardCore.Templates.Core`, `OrchardCore.AdminTemplates.Core`, `OrchardCore.Templates.Assisted.Core`, `OrchardCore.Widgets`, `OrchardCore.Rules` and `CrestApps.OrchardCore.SiteResources.Core`, which have no admin pages of their own for templates, layers or resources, so it adds no other menu for them. Orchard Core has the three core template features since OrchardCMS/OrchardCore#20563.

## Admin

- **Design > Customizations**: the profiles. Add, duplicate, rename, preview, publish, unpublish and delete them, and restore an earlier published version.
- A profile's page: its front-end and admin templates, stylesheets, scripts and widgets, and what the site has of its own underneath. **Add** opens a dialog of the kinds of items; a template can start from a theme's or feature's own file.

## Recipes and deployment

The `AppearanceProfiles` recipe step and the **Appearance profiles** deployment step carry the profiles.

## AI

With Orchard Core AI Agent on, the **Theme design** tools read the active themes' shapes and sources and change the profile the user works on, and the **Theme Designer Agent** profile template bundles the design tools for the admin chat widget. An agent made from it can't publish or discard; the user publishes the profile, or uses the **Theme designer agent** the feature adds, which asks for approval.

## Extending

- Add a kind of item with `ThemeProfileItemOptions.AddSource`, a `DisplayDriver<ThemeProfileItem>` and, to check or react to changes, an `IThemeProfileItemHandler`.
- Inject `IThemeProfileManager` and `IThemeProfileItemManager` to read or change profiles (every call checks the owning module's permission), `IThemeProfilePublisher` to publish and restore them, `IThemeProfileContext` for the profile the current page is rendered with, `IThemeShapeExplorer` for the active themes, their shape bindings and template sources, and `IThemeFileTemplates` for the template files of every theme and feature.

## Documentation

- User Manual: [Theme Designer](../../CrestApps.Docs/docs/user-manual/administration/theme-designer.md)
- Technical Manual: [Theme Designer](../../CrestApps.Docs/docs/modules/theme-designer.md)
