# CrestApps Orchard Core Theme Designer

Theme drafts over Orchard Core's front-end templates, admin templates and the site resources: only their designer sees them, until they publish.

## Features

| Feature | Id | What it adds |
| --- | --- | --- |
| Theme Designer | `CrestApps.OrchardCore.ThemeDesigner` | A per-user draft of template and site resource changes, previewed by its designer on the front end and the admin (kept out of Dynamic Cache for everyone else), and one list of everything live or drafted, to add, edit, compare, publish, restore and remove. |

The feature depends on `OrchardCore.Templates.Core`, `OrchardCore.AdminTemplates.Core`, `OrchardCore.Templates.Assisted.Core` and `CrestApps.OrchardCore.SiteResources.Core`, which have no admin pages, so it adds no other template or resource menu. Orchard Core has the three core template features since OrchardCMS/OrchardCore#20563.

## Admin

- **Design > Customizations**: every live template, stylesheet and script with what the signed-in user's draft does to it. Add, edit and rename by hand, start a template from a theme's or feature's own file, publish one change (with what it needs), several or the whole draft, and restore an earlier version from the history. The page always shows the published admin, so a draft that breaks the admin can still be discarded.

## AI

With Orchard Core AI Agent on, the **Theme design** tools read the active themes' shapes and sources and write to the user's draft, and the **Theme Designer Agent** profile template bundles the design tools for the admin chat widget. An agent made from it can't publish or discard; the user publishes on the review page, or with the **Theme designer agent** the feature adds, which asks for approval.

## Extending

Inject `IThemeDesignDraftService` to read or change the signed-in user's draft (every call checks the owning module's permission), `IThemeDesignPublisher` to publish it, `IThemeDesignHistory` for earlier versions, `IThemeDesignOverview` for the merged list, `IThemeShapeExplorer` for the active themes, their shape bindings and template sources, and `IThemeFileTemplates` for the template files of every theme and feature.

## Documentation

- User Manual: [Theme Designer](../../CrestApps.Docs/docs/user-manual/administration/theme-designer.md)
- Technical Manual: [Theme Designer](../../CrestApps.Docs/docs/modules/theme-designer.md)
