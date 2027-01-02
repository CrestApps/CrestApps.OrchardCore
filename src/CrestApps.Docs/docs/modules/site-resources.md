---
sidebar_label: Site Resources
title: Site Resources
description: Stylesheets and scripts kept in the site, minified, served from versioned addresses, and added to every page, to the pages of chosen themes, or only where a template asks for them.
user_manual: user-manual/administration/site-resources
---

| | |
| --- | --- |
| **Features** | Site Resources (`CrestApps.OrchardCore.SiteResources`), Site Resources Core (`CrestApps.OrchardCore.SiteResources.Core`, dependency only) |
| **Permission** | Manage site stylesheets and scripts (`ManageSiteResources`, security critical) |
| **Admin menu** | Design > Site resources (with Site Resources on) |

Site Resources keeps CSS and JavaScript in the site itself, so a theme can be restyled, or a template can get the script it needs, without deploying files. Each resource is minified when it is saved (with [NUglify](https://github.com/trullock/NUglify)), served from its own address with a content hash, and registered with Orchard Core's resource manager.

## Features

| Feature | What it has |
| --- | --- |
| **Site Resources Core** (`SiteResourcesConstants.Features.Core`) | Everything the resources need to work: storage, validation, their addresses, adding them to pages, the permission, the editor form, and the recipe and deployment steps. It has no menu or page. |
| **Site Resources** (`SiteResourcesConstants.Features.SiteResources`) | The admin pages under **Design > Site resources**, which change the live resources at once. Depends on Site Resources Core and CrestApps Resources. |

A module that needs the resources but not those pages depends on Site Resources Core. The [Theme Designer](theme-designer.md) does: it edits the resources in its own pages, with the same editor form. A site that had Site Resources on before the split gets Site Resources Core turned on when it starts.

Site Resources Core goes off with the last feature that needs it. Pages then stop getting the resources and their addresses stop answering, but the resources stay stored and come back when one of the features is turned on again.

## What a resource is

| Member | What it does |
| --- | --- |
| `Name` | Unique. Letters, digits, dots, dashes and underscores, starting with a letter or digit (up to 100). It is the name templates ask for and the end of the resource's address. It can't be a name a module or theme already defines, such as `bootstrap`. |
| `Type` | `Stylesheet` or `Script`. |
| `Content` | The CSS or JavaScript as written (up to 1,048,576 characters). |
| `Minify` | Serve it minified (on by default). When the content can't be minified, it is served as written and the error is logged. |
| `Target` | `Frontend`, `Admin` or `Everywhere`. |
| `Themes` | The identifiers of the themes the resource is limited to, such as `TheBlogTheme` or `TheAdmin`. A page gets the resource only while one of them renders it, so a stylesheet can restyle one theme and stay out of the others, including after the site switches themes. Empty for every theme. |
| `Placement` | `Global` adds it to every page of its target. `OnDemand` only defines it, so a template adds it by name. |
| `Location` | `Foot` (default) or `Head`, for scripts. Stylesheets always go in the head. |
| `Dependencies` | Resources that must be on the page first, such as `jQuery`, `bootstrap` or another site resource. |
| `Position` | The order global resources are added, smallest first. |
| `Enabled` | Turn a resource off without removing it. |

The resources are a document-backed named catalog (`INamedCatalog<SiteResource>`, one cached document), so pages read them without a database query.

## How pages get them

`SiteResourcesFilter` runs before every full page (`ViewResult` and `PageResult`). It asks `ISiteResourceService.GetPageResourcesAsync(isAdmin, themeId)` for the enabled resources offered to the page's side and to the theme that renders it (`IThemeManager`: the admin theme on admin pages, the site's theme elsewhere), defines each one in the request's inline resource manifest with its address and dependencies, and registers the global ones. A stored resource the page is not offered (turned off, kept for the other side of the site or for another theme) is defined with nothing in it (`SiteResourceService.GetWithheld`): Orchard Core's resource manager fails the page for a name nobody defines, and this way a template that still asks for such a resource gets an empty tag. A template that asks for a name no stored resource has still fails, as with any resource. Because every resource is defined, a template can ask for an on-demand one by name:

```liquid
{% style name: "pricing-table" %}
{% script name: "image-slider", at: "Foot" %}
```

```html
<script asp-name="image-slider" at="Foot"></script>
```

### Stylesheet order

Site stylesheets are positioned last (`ResourcePosition.Last`), so they come after the theme's and the modules' stylesheets and their rules win at the same specificity. This holds for global and on-demand ones. Among site stylesheets, `Position` and `Dependencies` still decide the order. Styles a template writes itself in a `<style>` block still follow all of them, and a plain `<link>` a layout writes after its stylesheet tag does too. Scripts keep the order they are asked for in, so a script that needs a library lists it in `Dependencies`.

## Addresses and caching

A published resource is served at `/site-resources/{name}.css` or `/site-resources/{name}.js` (under the tenant's prefix), with `?v=` and the first 12 hex characters of the SHA-256 of what is served. An address with the current version is cached for a year (`immutable`); any other address is revalidated with an ETag. Front-end resources are public. A resource offered only to the admin is served to users with **Access admin panel**.

## Extending it

A page that edits a resource builds the form with `IDisplayManager<SiteResource>`, so it has every field of the Site Resources editor, and those other modules add to it with a display driver.

| Contract | Use |
| --- | --- |
| `ISiteResourceService` | Gets the resources a page gets, a resource's address, and prepares (minifies and versions) a resource. |
| `ISiteResourcesHandler` | Changes the resources offered to the page being rendered (its `IsAdmin` and `ThemeId` are on the context): add, replace or remove `SiteResourceEntry` items. |
| `SiteResourceValidator` | The rules every editor applies: name, uniqueness, names modules define, content, and no dependency on itself, directly or through other site resources. |
| `SiteResourceResponses` | Parses a requested file name and writes a resource with the caching headers above, for another endpoint that serves resources. |

## Recipes and deployment

Both steps are part of Site Resources Core, so they work without the admin pages. The `SiteResources` recipe step creates or updates resources, matched by `ItemId`. A deployment plan's **Site resources** step exports them all; what is served is worked out again on the receiving site. With CrestApps Recipes on, the step describes its JSON schema.

```json
{
  "steps": [
    {
      "name": "SiteResources",
      "Resources": [
        {
          "Name": "site-theme",
          "Type": "Stylesheet",
          "Content": ":root { --brand: #0f766e; } a { color: var(--brand); }",
          "Target": "Frontend",
          "Themes": ["TheBlogTheme"],
          "Placement": "Global"
        }
      ]
    }
  ]
}
```
