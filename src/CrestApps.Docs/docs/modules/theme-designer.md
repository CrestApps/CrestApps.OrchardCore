---
sidebar_label: Theme Designer
title: Theme Designer
description: Named appearance profiles of front-end and admin templates, stylesheets and scripts, and optionally widgets, previewed before anyone else sees them, published as a whole, restored as a whole or item by item, with AI tools that design through the admin chat widget.
user_manual: user-manual/administration/theme-designer
---

| | |
| --- | --- |
| **Feature Name** | Theme Designer |
| **Feature ID** | `CrestApps.OrchardCore.ThemeDesigner` |
| **Dependencies** | `OrchardCore.Templates.Core`, `OrchardCore.AdminTemplates.Core`, `OrchardCore.Templates.Assisted.Core`, `CrestApps.OrchardCore.Resources`, `CrestApps.OrchardCore.SiteResources.Core` |
| **Permissions** | Orchard Core's **Manage templates** and **Manage admin templates**, each with **Manage Liquid templates**; **Manage site stylesheets and scripts** |
| **Admin menu** | Design > Appearance and styling |

The Theme Designer keeps several looks for one site. Each is an **appearance profile**: a named set of front-end templates, admin templates, stylesheets and scripts, and with the [Theme Designer Layers](#layers-and-widgets) feature also of widgets. At most one profile is published, and visitors see the site with it. With none published they see the theme as it is.

<YouTube video="theme-designer-site-from-chat" title="Video of building and designing a whole website from the admin chat widget" />

- A profile is published as a whole. Switching from one profile to another, such as from Standard to Holiday and back, is one step and leaves nothing of the first behind.
- Changing a profile, the published one included, changes nothing for visitors until it is published again.
- Everyone who may design works on the same profiles. Each person chooses which profile they preview while they browse.
- Every publish keeps the whole profile as it was, and every save keeps the item as it was, so either can be taken back.

## What a page is rendered with

A page takes each template, stylesheet and script from the first of these that has one by its name:

1. the profile the person previews, or otherwise the published profile,
2. the site's own: Orchard Core's templates (`TemplatesDocument`, `AdminTemplatesDocument`) and the [site resources](site-resources.md), made outside the profiles, for example by a recipe,
3. the theme's own file.

The site's own items stay under every profile. A profile's page lists them, and lets a designer copy one into the profile, leave one out of the profile, or remove one from the site. Nothing a profile does writes to Orchard Core's template documents or to the site resource catalog, so publishing another profile never has to clean up after the last one.

| Way to change the look | When visitors see it |
| --- | --- |
| **Design > Appearance and styling**, the AI tools, the `AppearanceProfiles` recipe step | When the profile is published |
| The `Templates`, `AdminTemplates` and `SiteResources` recipe and deployment steps | At once, where the published profile has nothing by that name |
| The pages of Orchard Core's **Templates**, **Admin Templates** and **Assisted Templates** features, and of the **Site Resources** feature | At once, where the published profile has nothing by that name. The module depends on the core features only, which have no pages, so it adds no other template menu. A site that has these pages keeps them. |

## Storage

| What | Where |
| --- | --- |
| Profiles with their working copy (`ThemeProfile`) | YesSql, collection `ThemeDesigner` |
| The 50 newest published versions of each profile (`ThemeProfileVersion`), and the 50 newest saves of each item (`ThemeProfileItemVersion`) | YesSql, collection `ThemeDesigner` |
| The published snapshot | A cached document (`IDocumentManager`), so a visitor's page needs no query for it |
| Which profile each person works on and previews (`ThemeDesignUserState`) | YesSql, collection `ThemeDesigner`, one record for each person, read only for someone who may design |

Publishing writes one document: the published snapshot with a new version id. Every server sees the new id with its next request, and drops the cached shapes that carry the profile's tag.

## Working on a profile

`IThemeProfileManager` creates, duplicates, renames and deletes profiles, and keeps which one a person works on. A published profile can't be deleted. `IThemeProfileItemManager` changes the items. A profile holds up to 200.

- Each kind of item needs the permissions of whoever owns that kind, so a designer can only do here what they could do by hand elsewhere. Changing a widget needs **Manage layers** and **Edit content** for its content type, also to see its content, to take it out of the profile or to delete a profile that has it. Publishing a widget, or taking a published one off the site, needs **Publish content**.
- `SaveAsync` takes the revision the person started from. When someone else saved the item in the meantime, nothing is saved and the page says so; saving again replaces their change, which stays in the item's history.
- A template's Liquid is validated before it is saved. Names are shape types or alternates: letters, digits, underscores, dashes and dots. A Layout must keep the resource tags and `render_body`.
- A template that asks by name for a stylesheet or script nothing defines (`{% style name: "..." %}`, `{% script name: "..." %}`) is refused, because Orchard Core fails every page that uses it. The same check refuses taking out a resource a template asks for. It runs on every save, publish, restore and import.
- A stylesheet or script is validated with `SiteResourceValidator` and minified. One that can't be minified is refused until it is fixed or **Minify** is turned off.
- A template or resource can be renamed. The item keeps its history.

## Publishing and going back

`IThemeProfilePublisher` publishes, unpublishes and restores.

- `GetPlanAsync` says what a publish changes for visitors, compared with what they see now, and what is in the way. `PublishAsync` with the plan's token is refused when the profile or what is published changed since, so nobody publishes something they didn't review. When another profile is published, the plan names it (`UnpublishedName`) and lists what visitors stop seeing (`UnpublishedItems`) and what they see instead (`PublishedItems`). What changes for everyone who uses the admin is in `AdminItems`, and the page shows it in a card of its own. A change says when it takes the place of what the site has of its own by that name (`ReplacesSite`).
- A publish and an unpublish end the preview of the person who does it, whichever profile they previewed, so they see what visitors see. Other people keep their preview. That is part of `PublishAsync`, `UnpublishAsync` and a `RestoreAsync` that publishes, so it also holds for the AI tool.
- A publish checks the permission for every item that changes and the site as it would be afterwards. When anything is in the way, nothing is published. Unpublishing gets the same checks, because one of the site's own templates may ask for a stylesheet only the profile has. While the feature that brings a kind of item is off, only someone who may do everything on the site can publish, unpublish or delete changes to such items.
- `RestoreAsync` takes the profile back to an earlier published version, and publishes it when asked. `RestoreItemAsync` takes back one item of it. When that publish is refused, the profile stays as it was too.
- `IThemeProfileItemManager.RollBackAsync` takes one item back to an earlier save. It changes the profile only; visitors see it with the next publish. It also takes back an item that isn't in the profile any more: `ListAsync` with `ThemeProfileItemShow.TakenOut` lists those, also the ones a restore took out. When the profile has another item by that name now, that one is taken out in its place.

## Layers and widgets

| | |
| --- | --- |
| **Feature Name** | Theme Designer Layers |
| **Feature ID** | `CrestApps.OrchardCore.ThemeDesigner.Layers` |
| **Dependencies** | `CrestApps.OrchardCore.ThemeDesigner`, `OrchardCore.Layers.Core` |
| **Permission** | Orchard Core's **Manage layers** |

The feature adds widgets to the profiles, and a page for the site's layers.

- A **layer** has a name, a description and a rule: the conditions that must all be met for its widgets to show. Layers belong to the site, not to a profile. They are the ones of Orchard Core's [Layers](https://docs.orchardcore.net/en/latest/reference/modules/Layers/) (`ILayerService`), so every profile and the site's own widgets share them. **Design > Layers** lists, adds, edits and deletes them.
- A **widget** is a content item of any type with the **Widget** stereotype, edited with that type's own editor. It has a layer, a zone of the layout and an order in that zone. It belongs to one profile, so it is previewed, published, restored and rolled back with it.

Widgets are on the profile's page with its other items, and **Add** offers every type of widget you may use. The list has them as a page shows them: by zone, in the order of the site's list of zones, then by their order in the zone. Each row shows its zone, order and layer. The **Zone** and **Order** fields of the editor move a widget; one saved without an order goes last in its zone. A line above the list says how many widgets the site has of its own, which show with every profile.

The feature is separate because it turns Orchard Core's `OrchardCore.Layers.Core` on, and with it Widgets, Rules and Scripting. It doesn't need `OrchardCore.Layers`. When that feature is on too, its **Design > Widgets** page and **Design > Layers** edit the same layers.

:::note[A site that had Layers turned off]

`OrchardCore.Layers.Core` also renders the widgets the site has of its own, outside the profiles. If the site has some from before Layers was turned off, they show again once this feature is on.

:::

- **Storage.** A widget is an item of the profile, never a content item of the site, and names its layer. The site's own widgets keep rendering next to the profile's, whichever profile is published.
- **A layer applies at once.** Saving one changes when the widgets in it show, also those visitors see now. It isn't part of what a profile publishes, restores or keeps versions of. The page of a layer says so, and lists the profiles that use it.
- **A layer without conditions** never shows its widgets. For every page, add a **Boolean condition** that is true. The name can't change, because widgets refer to it.
- **Deleting a layer** on **Design > Layers** is refused while a widget is in it, and the message names the profiles. It looks at each profile as it is saved and as visitors see it, and at the site's own widgets. Earlier versions of a profile don't count.
- **A layer that is gone.** Orchard Core's own page looks only at the site's widgets before it deletes a layer, so it can delete one a profile uses. Nothing fails then: no page shows the widget, its row says **Not used: layer deleted**, and publishing, restoring and rolling back still work. The publish page, and the message after publishing or restoring, name the widgets no page shows. The widget shows again when the site has a layer by that name. Putting a widget in a layer the site doesn't have is refused.
- **Conditions** are edited with the rule editor of `OrchardCore.Rules` and take every condition the site's features add. A condition that fails, for example because of an error in its script, is logged and hides the profile's widgets in that layer alone. When the feature that brings a condition is off, the layer can't be read: the profile's widgets in it don't show, and the list says so. All layers are one document, so none can be saved until that feature is on again or the layer is deleted, because saving would lose the settings of that condition.
- **Zones** are the ones on the site's list, the ones the layout in use renders (read from its `render_section` or `RenderSectionAsync` calls), and any other that a widget of the profile is in. **Edit zones in a new tab**, by the **Zone** field of a widget, opens the site's list. It is the setting (`LayerSettings`) that Orchard Core's Layers edits under **Settings > Zones**, so both pages show the same list. A zone that a saved or published profile uses, or one of the site's own widgets, can't be taken off it. A layout finds a zone by its exact name, so a widget saved or imported with other capitals gets the name as the layout writes it, or as the list does when the layout doesn't render it. The site's list is for every theme, so a zone on it may be missing from the layout of a profile. The **Zone** field then doesn't offer it, a widget in it is marked **Not shown: no such zone in the layout**, and the publish page says so. A layout that can't be read, because it is made by code, is taken to show every zone.
- **Deleted types.** When the widget type is deleted, no page shows the widget, and the list says **Not used: type deleted**. The profile keeps it, and it shows again when the type is back.
- **Handlers.** The content item gets the handlers of creating, editing and validating, like the items of a Flow or a Bag. It is never saved on its own, so what runs on saving or publishing a content item, such as a route, a title pattern or indexing, doesn't run for it.
- **Media.** Files picked from the media library work as anywhere. Files uploaded to an attached media field are kept in the folder of the widget, which stays the same in the profile's versions and duplicates. With **Secure Media** on, visitors are refused those attached files, because no content item exists to check them against. Use the media library there.
- **Shapes.** Widgets render with Orchard Core's `Widget_Wrapper` and its alternates `Widget_Wrapper__[ContentType]` and `Widget_Wrapper__Zone__[Zone]`, so a theme styles them like the site's own.
- **Turning the feature off** keeps the widgets in the profiles and the layers in the site. Nothing shows a profile's widgets until it is on again. Until then a profile's page marks them 'Not used: feature off', and only someone who may do everything on the site can take them out or publish that change.

## Preview

A person turns the preview on with **Preview**, a button beside each profile that isn't published or has unpublished changes, and on the profile's own page. It opens the home page of the site in a new tab with that profile, for that person only: visitors keep seeing the published profile. The page they came from shows which profile they preview when they return to it. The button posts to `ThemeDesignerController.Preview` with the antiforgery token, and the action follows a `returnUrl` of the same site only. When the preview can't start, the tab shows the list of profiles with the reason. The published profile without changes has **Preview** in its **Actions** menu, which stays in the same tab.

Adding, duplicating or opening a profile doesn't turn the preview on. These AI tools do, for the person they act for: `createThemeProfile`, `selectThemeProfile`, `setThemeDesignPreview`, and the first save on a site that has no profile yet. The preview stays on, also after signing out and in again, until the person stops it, publishes, unpublishes or deletes that profile.

While a designer previews a profile:

- `ThemeProfileShapeBindingResolver`, registered before Orchard Core's template resolvers, renders the profile's templates. It serves visitors the published profile the same way.
- `ThemeProfileSiteResourcesHandler` (an `ISiteResourcesHandler`) puts the profile's stylesheets and scripts on the page.
- Previews bypass Dynamic Cache and the caches of Razor's `<cache>` and `<distributed-cache>` elements, so they never reach other visitors.
- A small bar at the bottom left of each page names the profile, with a link to it and **Stop preview**.

The admin pages of the Theme Designer render without the admin templates, stylesheets and scripts of any profile, previewed or published (`ActiveThemeProfile.LeavesAdminAlone`). A profile that breaks or hides the admin can still be corrected or unpublished there, at `/Admin/appearance-and-styling`. The sign-in page shows no profile either when its `returnUrl` is one of these pages, so someone who is signed out gets there through the address of the profiles. The dynamic cache and `<cache>` keep nothing of these pages and give them nothing.

## Theme shapes and files

`IThemeShapeExplorer` tells a designer, or the AI, what can be replaced: the active themes, the shape types and alternates their shape tables bind, and the source of the file that renders each one.

**Add > From a theme** lists the template files of the themes and of the features that are on (`IThemeFileTemplates`, on Orchard Core's `SourceTemplatesService`). A Liquid file can start a template, also one of a theme that isn't active. A Razor file can only be read. A template remembers the file it started from (`ThemeTemplateFile`), and the list says when that file changes later.

`IThemePagePreviewer` renders a page of the site as the signed-in designer, with their own cookies, and returns its status, error, stylesheets, scripts, body markup, and every template that rendered it. Redirects are reported rather than followed.

### Which template drew what

No list says which template to replace for a part of a page: a module can bring templates nobody documented, and a page can use a name that only one content item has. So the previewer asks for a copy of the page in which each shape's output is marked, and `ThemePagePreview` returns:

- `BodyMarkup`: the whole body, in which what template 3 drew is between `<!--3-->` and `<!--/3-->`.
- `RenderedTemplates`: each template with its number, the name a replacement must take, where the one used comes from, every more specific name for that content only, the templates that wrap it, and whether its output went to the body, the head, an attribute, title, script or SVG drawing, or nowhere. Parts that code draws, such as pagers, are in it too, with the names of what a template can read from `Model`.

The names are the ones Orchard Core itself used: they are read when it has chosen the template, with the same resolvers and the same shorter forms of a name (`Widget__Notice`, then `Widget`).

- Only a request with the previewer's header, by someone who may change a kind of item, is marked. Visitors never get marks, whatever they send.
- A marked page neither reads nor fills Dynamic Cache or the caches of Razor's `<cache>` and `<distributed-cache>` elements, and is sent with `Cache-Control: no-store`.
- A mark is letters and digits that start with an id made up for that page. It breaks nothing in an attribute, a title or a script, and text on the page can't pass for one. The previewer takes the marks out before anyone reads the page.
- Each mark holds what there is to know about its template, so it doesn't matter which server of a site renders the page.
- A shape that draws nothing stays empty, because templates ask whether a part is empty.

What a page's own view draws, such as most of an admin page, isn't a shape: no template replaces it.

Orchard Core's own **Write shape debug information** setting stays off. It applies to every request of the site, and its comments also end up in attributes and titles.

## Recipes and deployment

The `AppearanceProfiles` recipe step adds profiles, or replaces the items of those the site has by the same `ProfileId` or name. It checks what it imports like a designer's save. A profile that would break the site isn't imported, and the recipe reports why. A `ProfileId` or `ItemId` is one a site made, 26 characters long; leave them out in a recipe you write yourself.

```json
{
  "name": "AppearanceProfiles",
  "Layers": [
    {
      "Name": "Home page",
      "LayerRule": {
        "Conditions": [
          { "$type": "OrchardCore.Rules.Models.HomepageCondition, OrchardCore.Rules", "Name": "HomepageCondition", "Value": true }
        ]
      }
    }
  ],
  "Profiles": [
    {
      "Name": "Holiday",
      "Description": "From December 1.",
      "Publish": false,
      "Items": [
        {
          "Kind": "SiteTemplate",
          "Name": "Content__Article",
          "Content": "<article>{{ Model.ContentItem.DisplayText }}</article>"
        },
        {
          "Kind": "Stylesheet",
          "Name": "snow",
          "Resource": { "Name": "snow", "Type": "Stylesheet", "Content": "body { background: #eef; }" }
        },
        {
          "Kind": "Widget",
          "Name": "Banner",
          "Properties": {
            "Layer": "Home page",
            "Zone": "Header",
            "ContentItem": { "ContentType": "Html", "HtmlBodyPart": { "Html": "<p>Happy holidays</p>" } }
          }
        }
      ]
    }
  ]
}
```

`Publish: true` publishes the profile once it is imported. The **Appearance profiles** deployment step exports every profile as it is now, with its unpublished changes. It has an option to publish the published one on import. That profile is then exported as visitors see it, without its unpublished changes.

A widget's `Properties` hold its `Layer`, `Zone`, `Position`, `ShowName` and `ContentItem`; the easiest way to write one is to export it.

`Layers` holds the layers those widgets are in, and the deployment step adds them by itself. A layer the site doesn't have is added; **one it has by the same name stays as it is**, because the site's other widgets use it too. To replace the site's layers, use Orchard Core's `Layers` step, which comes with `OrchardCore.Layers`. A `LayerRule` is written as that step exports it. When a layer can't be read, the recipe reports it and adds the rest. A widget whose layer the site doesn't have is still imported, and shows once the layer is there.

Widgets and layers need the **Theme Designer Layers** feature on the site that imports them.

## Starter designs

A starter design makes the templates and the stylesheet of a profile from a handful of values. **Add profile** starts a profile with one, **Add** in a profile applies one, and **Change design** on the profile's page changes its values. The AI does the same with `applyStarterDesign`. Three come with the module: **Hearth**, **Meridian** and **Marquee**.

- **It draws any content type.** The designs have no template for a `Drink` or an `Event`. The `content_card` Liquid filter reads what a card shows from the fields of an item: the picture, price, date, place, text and link, by the kind of field and the words in its name. `content_cards` reads the items of a section, with drafts for the person who previews and published items only for visitors. A section with dates shows what comes next, and looks for it among the 200 items published last. Items without a date come after the ones that have one. A date in a text field is read when it has one meaning, such as `January 15, 2027, 6 PM` or `2027-01-15`, and is shown as it is written otherwise. Applying a design says when a type has no date field, when dates can't be read, and when every item is over.
- **An item's page loses nothing.** The top of the page takes over a field only when it can show all of it. A long introduction, one with links, or a field with several pictures stays in the content.
- **It also replaces the templates the active theme has for its own content**, such as `Content__BlogPost`, so no page keeps the old look. Templates of a theme that becomes active later are not covered until the design is applied again.
- **It asks about the site's own templates.** A site, or the recipe it was made with, can have templates of its own for one content type or menu, such as a `Content__LandingPage` with the sections and the form of the home page. They show more than the content, so the design takes their place only when someone says so: `ThemeStarterDesignPlan.SiteTemplates` names them and `ThemeStarterDesignRequest.KeepSiteTemplates` answers. Without an answer a first `ApplyAsync` changes nothing. Applying again keeps the earlier answer. The ones a design can't do without, such as `Layout`, are in `ReplacedSiteTemplates` and named in the result. The site keeps them all.
- **Pictures are checked.** With Orchard Core's **Media** feature on, the form has its media picker for a logo or picture, and a new value that isn't in the library is refused.
- **Values are data, never code.** Each has a type (color, font, text, multi-line text, link, image, phone, e-mail, boolean), is checked by it, and is encoded for the place it goes to. A value can't add HTML, CSS, script or Liquid. A text color that can't be read on its background is moved until it reaches a contrast of 4.5, and the result says so. **Show the header in the color of the bands** makes the header dark or light with its text and menu button to match.
- **Nothing is requested from another site.** The fonts are lists of fonts devices have. Bootstrap and Font Awesome come from Orchard Core's own resources.
- **It keeps what it replaces.** Applying a design saves each item as any other save does, so its history has the version before. An item the design didn't make, or that someone changed since, is only replaced when the person says so. Applying again changes only what differs. One thing comes back by itself: a stylesheet `site-design` that is off or lost most of the design's rules, because no page has a design without it.
- **A section shows items, not their list.** When a section names the type of a page that lists others, and the site has only that one page, the home page shows what the list holds.
- The profile remembers the design and its values (`ThemeProfile.StarterDesign`), which duplicating, versions, recipes and deployment carry along.
- A design's Layout doesn't draw the `Navbar` shape of the CrestApps Theme, with its sign-in, cart and color mode buttons. Add the shape to the Layout of the profile when the site needs it.

### Adding a design from another module

Put the files in the module and name the folder:

```csharp
services.Configure<ThemeStarterDesignOptions>(options => options.AddFolder("My.Module"));
```

```text
StarterDesigns/
  Shared/              what every design next to it has, unless it has a file by the same name
    design.json
    Layout.liquid
    base.css
  Harbor/              a design
    design.json        name, displayName, description, bestFor, previewImage, order, parameters
    Content.liquid     one file for each template, named after its shape
    design.css         the .css files become one stylesheet, `site-design`
```

In a file, `[[accent]]` writes a value, `[[#phone]]...[[/phone]]` keeps a part when there is one and `[[^logo]]...[[/logo]]` when there is none. A color also has `[[accent.on]]`, the text color that reads on it, and `[[background.scheme]]`, `light` or `dark`. The part between `[[#sections]]` and `[[/sections]]` is repeated for each section of the home page. A design with an unknown name or a `design.json` that can't be read is left out, and the log says why.

A design that isn't made of files implements `IThemeStarterDesignProvider`. To apply one from code, inject `IThemeStarterDesignManager`: `PlanAsync` checks a request and says what it would replace, and `ApplyAsync` does it. Both check the permissions of the signed-in user. `ValueErrors` says which parameter or section an error is about, and `NamesParameters` has messages name the parameters, for a caller that knows those and not the labels of the form.

## Adding a kind of item

The **Add** dialog lists the sources registered in `ThemeProfileItemOptions`. Another module adds one:

```csharp
services.Configure<ThemeProfileItemOptions>(options => options.AddSource("Icon", source =>
{
    source.DisplayName = S["Icon"];
    source.PluralName = S["Icons"];
    source.Description = S["The icon browsers show on the tab."];
    source.Icon = "fa-solid fa-image";
    source.Order = 70;
    source.Permissions = [MyPermissions.ManageIcons];
}));
```

- The editor is a `DisplayDriver<ThemeProfileItem>` for that kind. It keeps its own data in `ThemeProfileItem.Properties`, which versions, history, recipes and deployment carry along.
- An `IThemeProfileItemHandler` checks and reacts: `ListingAsync` can give the items an order in the list other than by name, `ChangingAsync` before a save, `DeletingAsync` before a profile is deleted, `PublishingAsync` before a publish (all three can refuse, and `PublishingAsync` can also warn without refusing), and `PublishedAsync` after one.
- `IThemeProfileContext.GetActiveAsync()` returns the profile the current page is rendered with, to put the items on the page.
- A `ThemeProfileItemSource-[Kind].Link` view replaces the card in the dialog, and `ThemeProfileItemSourceView-[Kind]` the view that shows the item in comparisons and versions.

## AI tools

With **Orchard Core AI Agent** on, the Theme Designer adds the **Theme design** tools. They act as the signed-in user and change the profile that user works on: the one they chose, or else the published one, or else the newest. When the site has no profile, the first save creates one and shows it to the user. The tools publish only when asked, and don't edit widgets or layers. See the [AI function catalog](../ai/tools.md#theme-design-tools).

The tools are built to keep a model's theme working, not only valid:

- A new design starts with a [starter design](#starter-designs): `listStarterDesigns`, then `applyStarterDesign` with the user's colors, fonts and texts, which takes one approval for all of its templates. Wrong values are refused before anything is saved, and the answer names each one. When the site has templates of its own the design would take the place of, the answer names them, and the model calls again with `siteTemplates` `keep` or `replace`: `replace` for a new site or a whole new design, and what the user says otherwise. The model writes templates of its own only for what the design lacks, or when the user wants something no design comes close to.
- `saveSiteResource` refuses a stylesheet that hides or recolors the parts of the profile's starter design, because the values of the design do that without making a text or button unreadable. The model says `changesDesign` when the user asked for what the values can't do. The stylesheet `site-design` itself is only changed when the user asked for that, and never replaced by one with few of its rules. A template of the design can be changed, but replaced or removed only when the user asked for it. These are rules for the AI only: a person can save any stylesheet or template in the admin.
- The first `applyStarterDesign` of a profile has to say the address, opening hours, phone number and e-mail address, or that the user gave none. The tools compare them with the messages of the person in the chat, and `checkSitePages` with the pages too, because the agent that makes the design knows only the job it was handed. The currency sign of prices is taken from a price the person wrote with one. It is never taken from the site's culture, which says nothing about the currency. A design from another module asks for a value the same way with `"mustBeAnswered": true` on its parameter. A label in front of such a value, such as "Address:", is taken off, because the design writes it. An e-mail address the person gave only for the messages of a form, such as "contact form messages go to admin@example.com", is refused in every value. One that is only written near a form is used, and the answer asks the model to tell the person that visitors see it.
- `getThemeDesignOverview` returns a design guide (the `theme-design-guide` prompt template in AI Agent, which a site can override like any prompt template). It tells the model to decide first between a **restyle** (keep the theme and its stylesheets, override on top) and a **new theme** (a starter design that is then adapted, or else an own Layout and class names, every content template replaced and a complete stylesheet), and covers the shape names to use and the Liquid that works in Orchard Core.
- `saveShapeTemplate` refuses a Layout that stops loading the stylesheets and scripts the theme's own Layout loads, and quotes the lines to add back; a Layout that loads Bootstrap itself counts as a new theme and is saved with a warning naming what it left out, and a model can also name resources in `dropThemeResources`. It warns about heavy inline styling.
- A theme whose Layout creates a stylesheet in code can't be replaced by a Liquid Layout for a restyle: CrestApps Theme builds its color scheme stylesheet that way, so it is restyled with stylesheets and content templates.
- `previewThemePage` lets the model check each change on the real page, and shows it [which template drew what](#which-template-drew-what), so it replaces the right one. `findPageTemplates` finds the templates around a text on the page, such as a button the user mentions. The agents look there first, and search `listThemeShapes` only for a part no page shows yet.
- A page that isn't published is previewed by its content item, so the model sees drafts. `checkSitePages` looks at the home page and a page of every content type, drafts included, and lists what a visitor would trip over, such as a page the new theme forgot, a dead link or a form that goes nowhere. The agents call it before they report. It reads the markup and can't judge colors.
- Nothing is left out without a word: a long page, a long template and a long list come in parts, and each result says what is left.

The **Theme Designer Agent** profile template gives an assistant the design tools as an agent: add it on the assistant's **Capabilities** tab, for example on the profile the admin widget uses, and ask the widget things like "make the site look like a modern bakery, warm colors and rounded cards" or "make me a holiday look next to the one we have". To build a whole site and not only its looks, start from the [Site builder](../ai/profile-templates.md#site-builder). An agent made from this template has no publish or discard tool: the user publishes from **Design > Appearance and styling**. The **Theme designer agent** the feature adds has none either. The **Site structure agent** publishes a profile, or discards its changes, when the user asks for it by name; the chat asks the user to **Allow** or **Deny** each call. `applyStarterDesign`, `saveShapeTemplate` and `saveSiteResource` are registered as `Security` tools, so the chat also asks before a design is applied and before each template, stylesheet or script is saved: the designer's own pages run what is in the profile they preview, and text on a page the model reads must not be able to save a script that then runs as the designer.
