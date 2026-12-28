---
sidebar_label: Theme Designer
title: Theme Designer
description: Per-user theme drafts over Orchard Core's front-end and admin templates and the site resources, previewed by their designer, published one by one or together with a history to restore from, with AI tools that design through the admin chat widget.
user_manual: user-manual/administration/theme-designer
---

| | |
| --- | --- |
| **Feature Name** | Theme Designer |
| **Feature ID** | `CrestApps.OrchardCore.ThemeDesigner` |
| **Dependencies** | `OrchardCore.Templates`, `CrestApps.OrchardCore.SiteResources.Core` |
| **Permissions** | Orchard Core's **Manage templates** and **Manage admin templates**, each with **Manage Liquid templates**, and **Manage site stylesheets and scripts** |
| **Admin menu** | Design > Appearance customizations |

The Theme Designer gives each designer a draft of changes to three things Orchard Core and CrestApps already own:

- front-end shape templates (Orchard Core's **Templates** feature, `TemplatesDocument`),
- admin shape templates (Orchard Core's **Admin Templates** feature, `AdminTemplatesDocument`),
- [site resources](site-resources.md) (stylesheets and scripts).

The designer sees the draft while browsing the site and the admin; nobody else does. Changes are published one by one, with what they need to work, or all at once, and every publish keeps what it replaced. The [AI tools](#ai-tools) write to the same draft, so a user can ask the admin chat widget to restyle the site and look at the result before anyone else sees it.

## Which version wins, and changes made elsewhere

**Design > Appearance customizations** is the one list of everything that changes how the site looks: one row per name, with what is live, wherever it was added, and what the signed-in designer's draft does to it. It has its own editors, because they save to the draft; Orchard Core's template editors and the Site Resources pages save straight to the live site, so the list doesn't send anyone there. Other ways to change the same items keep working:

| Way to change it | What it is for | When a change goes live |
| --- | --- | --- |
| **Design > Appearance customizations** | See everything in one place; add and edit front-end templates, admin templates, stylesheets and scripts by hand; compare, publish, restore and remove them. The AI tools' changes land here too. | When it is published |
| Orchard Core's Templates feature: its pages, recipes and deployment plans | Not needed for a designer's work. The feature stores the live templates, so the module still depends on it. | At once, for everyone |
| The Site Resources feature's pages (**Design > Site resources**), and the `SiteResources` recipe and deployment steps | Not needed for a designer's work. The pages are optional: the module depends on Site Resources Core only, which keeps and serves the resources. | At once, for everyone |

**Which one wins.** There is only ever one live template or resource per name, and all of these change that one. There is no hidden second copy: whoever saves or publishes last wins. A page is rendered with, in this order:

1. the draft of the designer who looks at the page, while their preview is on,
2. the live template,
3. the theme's own file.

**Edits made elsewhere.** A draft change remembers what was live when it was started (a fingerprint of the content and settings, without line endings). When the live version is no longer that one, the row says **Newer version live**, and publishing first shows which newer versions it would overwrite and asks for a second confirmation. An edit saved anywhere else isn't recorded in the history when it is saved. The history page says that what is live was changed somewhere else, and keeps that version the next time a publish, restore or removal here replaces it. So nothing these pages overwrite is lost, but an edit made elsewhere that is overwritten by another one made elsewhere is.

The form for a stylesheet or script is the Site Resources editor itself (`IDisplayManager<SiteResource>`), so both pages have the same fields. Two things are stricter here: a name can't change, because templates ask for a resource by its name, and content that can't be minified is refused until it is fixed or **Minify** is turned off.

## Drafts

A draft (`ThemeDesignDraft`) belongs to one user and holds up to 200 changes. Each change adds, replaces or removes a template or a resource. The drafts are kept in one cached document (`ThemeDesignDraftsDocument`), so a page finds its viewer's draft without a query.

`IThemeDesignDraftService` is the only way to change a draft, and checks the permission of the module that owns what changes: **Manage templates** for front-end templates, **Manage admin templates** for admin templates (which also need the Admin Templates feature on), both with **Manage Liquid templates**, and **Manage site stylesheets and scripts** for resources. A designer can only draft what they could change by hand.

- A template's Liquid is validated (`ILiquidTemplateManager.Validate`) before it is saved. Names are shape types or alternates: letters, digits, underscores, dashes and dots.
- A Layout must keep the resource tags and `render_body`.
- A template that asks by name for a stylesheet or script nothing defines (`{% style name: "..." %}`, `{% script name: "..." %}`) is refused, because Orchard Core fails every page that uses it. The names modules, the theme, the live site resources and the draft define are accepted; site resources have no version, so asking for one with a version is refused. Text in `{% comment %}` and `{% raw %}` is ignored. The same check refuses removing or dropping a resource that a template asks for. It applies to every way of saving: by hand, by the AI tools, on publish and on restore.
- A resource is validated with `SiteResourceValidator` against the published resources and the draft's own, and minified; a resource that can't be minified is refused so the draft never holds broken CSS or JavaScript. Rules another module adds to the site resources catalog apply too, on save, publish and restore.
- The edit page also runs the catalog's own rules against what is live. Turning a dependency between two live resources around by hand therefore takes two publishes: publish the one that stops depending on the other first.
- The edit page keeps the version it was opened with (`ShapeTemplateDetails.Version`, `SiteResourceDetails.Version`), which changes with what is live and with what the draft has. When someone published a newer version, or the draft changed in another tab or by the AI, saving stops and says so. The page keeps what was typed, and saving again replaces the newer version.
- `RevertAsync` drops one change, unless another template of the draft would then ask for something nothing defines. A live template that fails already doesn't stop it. `DiscardAsync` drops the whole draft, and `SetPreviewAsync` turns the preview off without losing the draft.

## Publishing

`IThemeDesignPublisher` publishes some changes or the whole draft.

- `GetPlanAsync` works out what a publish does: the chosen changes, the changes of the draft that have to go along, what is in the way, and which newer live versions it would overwrite. The review page shows that plan.
- A change goes along when the site would break without it: a stylesheet or script of the draft that a chosen template asks for, a resource that a chosen resource depends on, or, when a resource is removed, the draft's version of a live template that still asks for the old one. A stylesheet can be published without the template that uses it.
- `PublishAsync` checks the permission of every change and checks the site as it would be afterwards, then writes each templates document once and creates, updates or deletes the resources through the site resources catalog manager, so their handlers run. When anything is in the way, nothing is published. A template that was failing before the publish doesn't stop an unrelated change.
- The plan has a token. Publishing with the token of a plan that no longer matches, because the draft or a live version changed after the review, is refused, so a designer never publishes something they didn't see. Without a token, as the AI tool calls it, a publish that would overwrite a newer live version is refused.
- Published changes leave the draft; the others stay.

## History

`IThemeDesignHistory` lists, restores and removes. Every publish, restore and removal saves what was live before, including that nothing was, and what is live after it, with who did it and when. The 50 newest versions of each name are kept, in the `ThemeDesigner` collection.

- **Restore** makes an earlier version live for everyone at once. Restoring a version from when nothing was live removes the item.
- **Use the theme's own file** (**Remove** for a stylesheet or script) removes the live version at once, so the theme's file is used again.
- Both go through the same permission and safety checks as a publish, and both are recorded, so they can be undone too. The designer's draft is left as it is.
- A restore or removal is also refused when the designer's own draft needs what is live now, for example when a drafted template asks for the stylesheet it would take away, because every page they preview would fail. The message names the template and the stylesheet or script, and says which change of the draft to edit or drop first. Publishing that change instead doesn't help, because the live site would then need the same thing. A stylesheet or script the draft has its own copy of can be restored or removed.

## Preview

While a designer with a draft browses (and has not turned the preview off):

- `ThemeDesignPreviewShapeBindingResolver` renders the shapes the draft changes with the draft's Liquid. It is registered before Orchard Core's template resolvers, so a drafted template wins over a published one. A template the draft removes falls back to the theme's own binding, or, when the theme has none for it, to the shape's next template (its other alternates, then its type and the shorter forms of the type), as it will once the draft is published. While a drafted or removed template renders, the resolver adds the `user` cache context and the draft's tag to the open cache block (`ICacheScopeManager`), so a `<dynamic-cache>` block or a `{% cache %}` tag around the shape keeps the result for the designer alone.
- `ThemeDesignSiteResourcesHandler` (an `ISiteResourcesHandler`) replaces, adds and removes the page's site resources with the draft's, served to the designer only from `/appearance-customizations/resources/{name}.css` or `.js`.
- `ThemeDesignPreviewCacheEvents` adds the `user` cache context and the draft's tag to every cached shape, before Dynamic Cache looks it up. Shapes rendered with the draft are cached for the designer alone and dropped whenever the draft changes, so a draft never leaks into what other visitors get.
- A small bar at the bottom left of each page says the draft is shown, with **Review** and **Stop preview**.

The Theme Designer's own admin page always renders without the draft, so a draft that breaks the admin layout can still be discarded there.

## Theme shapes

`IThemeShapeExplorer` tells a designer, or the AI, what can be replaced: the active front-end and admin themes, the shape types and alternates their shape tables bind (with the file that renders each one), and the source of that file (Liquid or Razor, read through `IShapeTemplateFileProviderAccessor`), so a new template can keep the theme's markup.

## Page previews

`IThemeDraftPagePreviewer` renders a page of the site as the signed-in designer by requesting it with their own cookies, so the page has their draft, permissions and theme. It returns the status code, the error of a failed page, the stylesheets it loads with their size and whether they are the site's own resources, the scripts, its body markup (without scripts, styles and SVG paths) and the templates that rendered it. For those, the request carries a one-time trace id, and `ThemeDesignShapeTraceEvents` records each shape's winning template (the draft's, a published template, or a theme or module file) with the name a replacement must take, such as `Content__Blog`. Redirects, such as to the login page, are reported rather than followed.

## AI tools

With **Orchard Core AI Agent** on, the Theme Designer adds the **Theme design** tools. They act as the signed-in user, through `IThemeDesignDraftService`, and everything they save goes to that user's draft. The template tools are offered only to a user who has **Manage templates** or **Manage admin templates** together with **Manage Liquid templates**, the permissions the draft asks for. See the [AI function catalog](../ai/tools.md#theme-design-tools).

The tools are built to keep a model's theme working, not only valid:

- `getThemeDesignOverview` returns a design guide (the `theme-design-guide` prompt template in AI Agent, which a site can override like any prompt template). It tells the model to decide first between a **restyle** (keep the theme and its stylesheets, override on top) and a **new theme** (own Layout and class names, the theme's stylesheets dropped for Bootstrap and the icons, every content template on the home and item pages replaced, and a complete stylesheet), and covers the shape names to use and the Liquid that works in Orchard Core.
- `saveShapeTemplate` refuses a Layout that stops loading the stylesheets and scripts the theme's own Layout loads, and quotes the lines to add back; a Layout that loads Bootstrap itself counts as a new theme and is saved with a warning naming what it left out, and a model can also name resources in `dropThemeResources`. It warns about heavy inline styling.
- `saveShapeTemplate` also refuses a template that asks by name for a stylesheet or script no module, theme or site resource defines, because Orchard Core fails the whole page for such a name. A theme whose Layout creates a stylesheet in code can't be replaced by a Liquid Layout for a restyle: CrestApps Theme builds its color scheme stylesheet that way, so it is restyled with stylesheets and content templates.
- `previewThemeDraftPage` lets the model check each change on the real page, and tells it which template drew each part, so it replaces the right one.

The **Theme Designer Agent** profile template gives an assistant the design tools as an agent: add it on the assistant's **Capabilities** tab, for example on the profile the admin widget uses, and ask the widget things like "make the site look like a modern bakery, warm colors and rounded cards" or "move the menu into a dark header with the logo on the left". An agent made from this template has no publish or discard tool: the user publishes from **Design > Appearance customizations**. The **Theme designer agent** the feature adds carries those two as well; the chat asks the user to **Allow** or **Deny** each call. `saveShapeTemplate` and `saveSiteResource` are registered as `Security` tools, so the chat also asks before each template, stylesheet or script is saved to the draft: the designer's own pages run the draft, and text on a page the model reads must not be able to save a script that then runs as the designer.
