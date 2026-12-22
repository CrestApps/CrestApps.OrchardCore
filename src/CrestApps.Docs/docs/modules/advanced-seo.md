---
sidebar_label: Advanced SEO
title: Advanced SEO
description: "Publish schema.org data, llms.txt and Markdown pages, set AI crawler rules, score pages for SEO and AI answers, and notify search engines."
user_manual:
  - user-manual/administration/advanced-seo
---

| | |
| --- | --- |
| **Module** | `CrestApps.OrchardCore.Seo` |
| **Feature** | Advanced SEO (`CrestApps.OrchardCore.Seo`) |
| **Category** | Content Management |
| **Depends on** | `OrchardCore.Contents`, `OrchardCore.Liquid` |

The module adds to Orchard Core's SEO what search engines and AI agents need to understand the site, and tells you how well each page serves them. It publishes structured data, offers the site to AI agents through [llms.txt and Markdown pages](#llmstxt-and-markdown-pages), sets [rules for AI crawlers](#ai-crawlers), [scores every page](#page-audits-and-scores) for search engines and AI answers, helps editors improve pages with [the SEO Expert](#the-seo-expert), and notifies search engines through [IndexNow](#indexnow). Structured data comes first: the site and its content items described with the [schema.org](https://schema.org) vocabulary, in JSON-LD. It has one engine, `IStructuredDataManager`, with two outputs:

- **Pages.** Every front-end page gets a single `<script type="application/ld+json">` in its head. The script is one `@graph`: the site's publisher (`Organization` or `Person`), the `WebSite`, and the content item the page displays or what code said about the page.
- **Agents.** The same engine builds the schema.org object of a content item for an answer. [NLWeb](nlweb.md) returns these objects, so an agent always gets the data the page publishes.

It builds on Orchard Core's SEO module and does not replace it. Orchard Core keeps the meta tags, Open Graph, Twitter cards and `robots.txt`. This module takes over the JSON-LD.

How to set it up is described in the User Manual under [Advanced SEO](../user-manual/administration/advanced-seo.md).

The overview video explains SEO, AEO, GEO, AIO and LLMO and tours the feature.

<YouTube video="seo-ai-visibility" title="Video of SEO and AI visibility: why it matters and what the five terms mean" start={16} end={103} />

<YouTube video="advanced-seo" title="Video of Advanced SEO: the site, its breadcrumbs and its publisher, a content type with the Schema.org part, and an item's details" />

<YouTube video="advanced-seo-assistant-and-administration" title="Video of Advanced SEO with an AI assistant: the tools, the SEO part, the permissions and the deployment plan steps" />

## One feature, with the rest switching on by itself

The module has one feature. Integrations with other modules are startups marked `[RequireFeatures]`, so they switch on when the other module is enabled:

| Enabled module | What it adds |
| --- | --- |
| Orchard Core **SEO** (`OrchardCore.Seo`) | Uses the SEO part's meta description and social image. Merges the JSON-LD an editor types in the part's **Google Schema** field into the page's graph, and stops Orchard Core from writing it a second time. |
| Orchard Core **Search** (`OrchardCore.Search`) | Adds a `SearchAction` to the `WebSite` node that points at `/search?terms={search_term_string}`. |
| **AI** (`CrestApps.OrchardCore.AI`) | Adds the [AI tools](#ai-tools) that configure the structured data. |
| **AI Agent** (`CrestApps.OrchardCore.AI.Agent`) | Adds the [SEO Expert](#the-seo-expert)'s tools and profile template. |
| Orchard Core **Autoroute** (`OrchardCore.Autoroute`) | Serves the [Markdown versions of pages](#llmstxt-and-markdown-pages) and writes [breadcrumbs](#breadcrumbs). |
| **Products** | Describes products as `Product` nodes with their offer. See [Products](#products). |
| **Reviews** | Adds the `AggregateRating` of a product's approved reviews. |

## Which content items are described

A page describes its content item when:

- the content type has the **Schema.org** part (`SchemaOrgPart`), and the item's **Publish no structured data about this item** is off; or
- the content type has a part a module describes on its own, such as `ProductPart`. Modules add these parts to `StructuredDataOptions.SelfDescribingParts`.

Other content items add nothing about themselves to their page; the page still describes the site. NLWeb answers describe every content item, so an agent always gets at least a name and a URL.

## The Schema.org part

The part's settings on a content type (`SchemaOrgPartSettings`) hold the schema.org type and the property mappings. They are part of the content definition, so the `ContentDefinition` recipe step and deployment plans carry them:

```json
{
  "name": "ContentDefinition",
  "ContentTypes": [
    {
      "Name": "BlogPost",
      "ContentTypePartDefinitionRecords": [
        {
          "PartName": "SchemaOrgPart",
          "Name": "SchemaOrgPart",
          "Settings": {
            "SchemaOrgPartSettings": {
              "SchemaType": "BlogPosting",
              "Properties": [
                { "Name": "headline", "Source": "Content", "Value": "Item:DisplayText" },
                { "Name": "image", "Source": "Content", "Value": "Field:BlogPost.Image" },
                { "Name": "author", "Source": "Content", "Value": "Item:Author" },
                { "Name": "keywords", "Source": "Content", "Value": "Field:BlogPost.Tags" },
                { "Name": "articleSection", "Source": "Fixed", "Value": "News" },
                { "Name": "wordCount", "Source": "Editor" }
              ]
            }
          }
        }
      ]
    }
  ]
}
```

| `Source` | `Value` |
| --- | --- |
| `Content` | A value of the content item: `Item:DisplayText`, `Item:Summary` (start of the body), `Item:Body`, `Item:Url`, `Item:Author`, `Item:PublishedUtc`, `Item:ModifiedUtc`, `Item:CreatedUtc`, `Item:Language`, `Site:Publisher` (a reference to the publisher's node), `Site:Name`, or a field as `Field:{Part}.{Field}`. |
| `Fixed` | The value, the same for every item. |
| `Editor` | None. Editors enter the value on each item, on the part's **Schema.org** tab; it is stored in `SchemaOrgPart.Values`. |
| `Liquid` | A Liquid template. It gets `ContentItem` (also the model), `Url` and `BaseUrl`. |

A dotted name, such as `offers.price`, sets a property of a nested object, which is created with its type (`Offer`) when the vocabulary knows it.

### Values are written in the shape their property expects

`SchemaOrgVocabulary` lists the types the editor offers (Google's rich result types and the common types) and, for each property, its kind. The kind decides how a value is written:

| Kind | Written as |
| --- | --- |
| Text, long text | Text; HTML becomes plain text. A list gives its items joined with commas. |
| Text list | An array; text gives one item per line. |
| URL, image | Absolute URLs. Media fields give the public URL of each file; an image can be several. |
| Date, date and time | ISO 8601. |
| Number, boolean | A JSON number or boolean. |
| Enumeration | The schema.org value, such as `https://schema.org/InStock`. `InStock` and `In stock` are understood too. |
| Object | An object of the property's type: text becomes `{ "@type": "Person", "name": … }`; a content picker gives the items' names and URLs; a reference such as the publisher is kept as it is. |
| JSON | The JSON as it is, such as an FAQ's questions built with Liquid. |

A property or type the vocabulary does not list is written as it is: text, or JSON when the text is a JSON object or array.

Fields are read by their type: `TextField`, `HtmlField`, `MarkdownField`, `NumericField`, `BooleanField`, `DateField`, `DateTimeField`, `TimeField`, `LinkField`, `YoutubeField`, `MediaField`, `ContentPickerField`, `UserPickerField` (user names) and `TaxonomyField` (tag names, or the names of the chosen terms). Other fields give their `Text` or `Value`.

### The editor

The part's settings editor (`schema-org-editor.js`) lists the types by group. Each mapping is a collapsible card styled like a Flow or Bag part item (`widget-editor`), with its property, level and source in the header, move and delete buttons, and an **Add property** menu below the cards. The editor posts the mappings as JSON in a hidden `Properties` input. For the chosen type it lists the properties with their level (required or recommended by Google, or other), and suggests a source for each:

1. the source the vocabulary names for the property, such as `Item:DisplayText` for `headline`;
2. a field named for the property, or with a known other name (`Tags` for `keywords`), whose kind fits;
3. a field of the very kind, for an image or a list;
4. otherwise the Liquid example for a complex value, or the editors.

**Add suggested properties** adds the required and recommended properties not mapped yet, and the optional ones a field is clearly named for. It leaves out what every item already gets (name, URL, description, dates and language) unless a field gives a better value. The AI tools use the same rules, through `SchemaOrgSuggestions`.

## How a node is built

`StructuredDataManager` creates the content item's node, then runs every `IStructuredDataProvider` in ascending `Order`. A provider that runs later overrides a property an earlier one set.

| Order (`StructuredDataProviderOrder`) | Provider | What it sets |
| --- | --- | --- |
| `Defaults` (-1000) | Content item defaults | `name`, `url`, `dateCreated`, `datePublished`, `dateModified`, `inLanguage` (with a `LocalizationPart`), and a `description` from the body (`BodyAspect`) |
| `Parts` (0) | Module providers | Domain data, such as a product's offers |
| `SeoMeta` (500) | Orchard Core SEO | `description` from the meta description, and `image` from the Open Graph or Twitter image |
| `SchemaOrgPart` (1000) | Schema.org part | The part's mappings and the values editors entered |
| `EditorJsonLd` (2000) | Editor's JSON-LD | The **Google Schema** field of the SEO part |
| `Site` (3000) | Site | Publisher and `WebSite` nodes; `publisher` and `isPartOf` on articles and web pages, when they are not set yet. A provider that refers to those nodes runs after it and finds them with `StructuredDataNodeIds.Publisher(baseUrl)` and `StructuredDataNodeIds.WebSite(baseUrl)`. |

After the providers run:

- What code said about the page (`IPageStructuredData.MainEntity`) is merged into the content item's node.
- A node without a type becomes a `WebPage`, or a `Thing` when it has no URL.
- A node without an `@id` gets `{url}#{type}`.

URLs are absolute. They are built from the site's **Base URL** setting, or from the request when that setting is empty.

The script is built when the theme's `Layout` shape is displayed, after the page's own view has rendered, so views and Liquid templates can still describe the page. It is written with the encoder that escapes `<`, `>` and `&`, so values cannot close the script element.

### Editor JSON-LD

When the SEO part's **Google Schema** field holds JSON-LD, the module parses it after processing its shortcodes:

- A node that has no `@id`, and either has the content item's type or is the only node, is merged into the content item's node. The editor's values win.
- Every other node, and every node of an item that is not described, is added to the page's graph.

Invalid JSON is logged and ignored. `SeoAspectJsonLdHandler` clears `SeoAspect.GoogleSchema` so Orchard Core's SEO driver does not write a second script. It does not clear it when **Add structured data to pages** is off, or when the item's **Publish no structured data about this item** is on.

## Describe a page in code

A page that is not a content item, such as a hard-coded About page or a module's own page, describes itself through `IPageStructuredData`, a scoped service:

```csharp
public sealed class AboutController : Controller
{
    private readonly IPageStructuredData _pageStructuredData;

    public AboutController(IPageStructuredData pageStructuredData)
        => _pageStructuredData = pageStructuredData;

    public IActionResult Index()
    {
        var page = JsonLd.CreateNode("AboutPage");
        page["name"] = "About Contoso";
        page["mainEntity"] = JsonLd.Reference("#founder");

        _pageStructuredData.MainEntity = page;
        _pageStructuredData.Add(new JsonObject
        {
            ["@type"] = "Person",
            ["@id"] = "#founder",
            ["name"] = "Ada Lovelace",
        });

        return View();
    }
}
```

- `MainEntity` describes the page. It gets the page's URL (from its `url`, or the request), the publisher and the web site, like a content item's node. On a page that shows a described content item, its properties are added to that item's node.
- `Add` adds other nodes to the graph, such as a `BreadcrumbList`.
- `Suppressed` turns off the page's script.

Views can do the same without code-behind:

```cshtml
@addTagHelper *, CrestApps.OrchardCore.Seo

<structured-data>
{ "@type": "ContactPage", "name": "Contact us", "telephone": "@Model.Phone" }
</structured-data>
```

```liquid
{% capture page_json_ld %}{ "@type": "ContactPage", "name": "Contact {{ Site.SiteName }}" }{% endcapture %}
{{ page_json_ld | structured_data }}
```

Both read the JSON-LD with `IPageStructuredData.AddJsonLd`: a node without `@id` describes the page (it becomes `MainEntity` or is merged into it), and a node with an `@id` is added to the graph. They write nothing to the page.

To describe pages by their route or another rule, write an `IStructuredDataProvider` that reads the request with `IHttpContextAccessor` and sets `context.MainEntity` when `context.ContentItem` is `null`.

## AI tools

When AI is enabled, the module adds these selectable tools, in the **Search engine optimization** category; the last eight need the AI Agent feature too. Add them to an AI profile, such as the one the admin's AI chat uses, to set up structured data by asking for it.

| Tool | What it does | Who may call it |
| --- | --- | --- |
| `getSchemaOrgOptions` | Without a content type: the content types with their schema.org type, and the types the vocabulary knows. With one: its settings, the values its items can give, a type's properties with their levels, and the suggested mappings. | View content types |
| `configureContentTypeSchemaOrg` | Adds the Schema.org part if needed, sets the type and merges (or replaces) the mappings, then adds the suggested ones unless `addSuggested` is false. Validates property names, sources and Liquid, and returns the required properties still missing. | Edit content types |
| `configureSiteStructuredData` | Reads or changes the publisher, logo, profiles and whether pages describe the web site and its search. | Manage the advanced SEO settings |
| `getContentItemStructuredData` | Returns the JSON-LD a published item's page publishes. | Who may view the content item it names |
| `getSiteSeoOverview` | The average score of each lens, pages by grade and the most common issues with their check ids. | View the SEO scores and reports of pages |
| `findSeoPages` | Audited pages, lowest score first, filtered by lens score, grade, failed check, content type or title. | View the SEO scores and reports of pages |
| `getPageSeoReport` | A page's scores and the checks it fails or meets in part, with evidence and fixes; `refresh` audits it again first. | View the SEO scores and reports of pages |
| `getPageMarkdown` | The published page as crawlers read it: head tags, headings, JSON-LD and Markdown. | View the SEO scores and reports of pages |
| `updateSeoMetadata` | Saves a page title and meta description to a draft of the item's SEO part. | Who may edit the content item it names |
| `updateSearchOptimization` | Saves the focus keyphrase, target questions and cornerstone flag to a draft. | Who may edit the content item it names |
| `proposeContentEdit` | Replaces one exact passage of a Markdown or HTML body in a draft, or adds one at the end; with only the id, returns the body's source. | Who may edit the content item it names |

The tools declare who may call them where they are registered ([Who may call a tool](../ai/tools.md#who-may-call-a-tool)): the structured data tools need the permission of the matching admin page, the reading tools need **View the SEO scores and reports of pages**, and the draft tools the right to edit the content item they name, so a caller never changes a page they could not edit in the admin. `getPageSeoReport` can audit the page again with **View the SEO scores and reports of pages**, since an audit only reads the published page.

## Site settings

`StructuredDataSettings`, `LlmsTxtSettings`, `AICrawlerSettings`, `SeoAuditSettings` and `IndexNowSettings` are site settings, so the `Settings` recipe step sets them:

```json
{
  "name": "Settings",
  "StructuredDataSettings": {
    "RenderOnPages": true,
    "PublisherType": "Organization",
    "PublisherName": "Contoso",
    "PublisherLogoUrl": "/media/logo.png",
    "SameAs": [ "https://www.linkedin.com/company/contoso" ],
    "IncludeWebSite": true,
    "IncludeSearchAction": true
  }
}
```

```json
{
  "name": "Settings",
  "LlmsTxtSettings": { "Enabled": true, "FullEnabled": false, "MarkdownPagesEnabled": true, "ContentTypes": [ "Article" ] },
  "AICrawlerSettings": { "SearchPolicy": "Allow", "UserFetchPolicy": "Allow", "TrainingPolicy": "Disallow" },
  "SeoAuditSettings": { "AuditOnPublish": true, "ReauditDays": 7, "DisabledChecks": [] },
  "IndexNowSettings": { "Enabled": true, "Endpoint": "https://api.indexnow.org/indexnow" }
}
```

The **Structured data settings**, **llms.txt settings**, **AI crawler settings**, **SEO audit settings** and **IndexNow settings** deployment steps write them into `Settings` steps like the ones above, so they move to another site with a deployment plan. The **Search Optimization** part is described to CrestApps Recipes for content definition steps.

Changing the settings needs the **Manage the advanced SEO settings** permission (`ManageAdvancedSeoSettings`). Administrators have it by default.

## llms.txt and Markdown pages

<YouTube video="seo-llms-txt-and-markdown" title="Video of llms.txt, llms-full.txt and Markdown pages" />

The settings' **llms.txt** tab offers the site to AI agents as the [llms.txt proposal](https://llmstxt.org) describes. Everything is off until you turn it on.

| Address | What it serves |
| --- | --- |
| `/llms.txt` | A Markdown index: the site's title and summary, the key links you type, and the newest pages of the content types you choose, each linked to its Markdown version. |
| `/llms-full.txt` | The same index with the Markdown of each listed page under its link, capped by a number of pages and a size. |
| `/{path}.md` | The Markdown version of a page, with YAML front matter (title, URL, description, language, type, dates). The home page is `/index.md`. A request whose `Accept` header prefers `text/markdown` gets it at the page's own URL; that response is `Cache-Control: private`, and the HTML page sends `Vary: Accept`, so shared caches never mix the two. |

How it works, and how it differs from Orchard Core's `robots.txt`:

- **A physical file wins.** As with `robots.txt`, a `llms.txt` in the tenant's static files is served as it is.
- **Sections come from providers.** `ILlmsTxtSectionProvider` writes sections into a structured `LlmsTxtDocument`, not plain text, so a module adds its own section without touching the others. The built-in provider writes the settings' sections.
- **One rule decides what is offered.** `ISeoContentVisibility` offers a published item only when anonymous visitors may view it, its page may be indexed (no `noindex` in the SEO part) and it is not excluded from the sitemaps or by the **Search Optimization** part. llms.txt, the Markdown pages, the audit and IndexNow all use it.
- **Cached.** Both files are cached for the minutes you choose and rebuilt when content is published, unpublished or removed, or the settings change. Pages are always rendered as an anonymous visitor sees them, whoever asks first, and the cache is kept apart per site address. Responses carry an `ETag`, `Last-Modified` and `X-Robots-Tag: noindex`.

A page's Markdown comes from the first `IContentMarkdownProvider` that gives one, for example the Markdown body of a `MarkdownBodyPart` that holds no Liquid or shortcodes. Otherwise the page's `Detail` display is rendered and converted from HTML with CrestApps.Core's `IHtmlToMarkdownConverter`. **Point pages to their Markdown version** adds `<link rel="alternate" type="text/markdown">` and a `Link` header to each page, so an agent that opens the page finds the Markdown.

## AI crawlers

<YouTube video="seo-ai-crawlers-and-indexnow" title="Video of the AI crawler rules on the Robots page: the four kinds, a preset, one crawler, an added crawler and robots.txt" start={116} end={311} />

Advanced SEO adds rules for the crawlers of AI companies to Orchard Core's `robots.txt`, through an `IRobotsHandler`, and its cards sit on Orchard Core's **Robots** settings page (`SeoConstants.RobotsSettingsGroupId`), below the **Rules** card. Crawlers are grouped by purpose: search (such as `OAI-SearchBot`), fetches a user asked for (such as `ChatGPT-User`), training (such as `GPTBot`) and AI use tokens (such as `Google-Extended`). Each group gets **No rule**, **Allow** or **Disallow**, a crawler can have its own override, and allowed crawlers get the admin path and the `Allow` and `Disallow` rules of the `User-agent: *` group the other handlers write (Orchard Core's **Additional rules**, for example), because a crawler with a group of its own ignores the `*` group. `Disallow: /` is not copied, so a site can close itself to all robots and still allow an AI crawler. There is no second place to type paths. Each crawler has one group: rules another handler writes for the same crawler are merged into it, and the **AI crawlers** card names those crawlers. Orchard Core's **Preview** card shows the result. Nothing is written until you pick a policy. Modules add crawlers to `AICrawlerOptions.Crawlers`; administrators add others on the Robots page, saved in `AICrawlerSettings.CustomCrawlers` (a user agent the module list already has is ignored).

### Add your own robots.txt rules

Orchard Core builds `robots.txt` with a `RobotsBuilder` that every `IRobotsHandler` (`OrchardCore.Seo.Abstractions`) adds to. To keep robots away from the pages of your module, add a handler. The rule joins the `User-agent: *` group, next to the site's own rules:

```csharp
internal sealed class MembersRobotsHandler : IRobotsHandler
{
    public Task BuildAsync(RobotsBuilder builder)
    {
        builder.ForAllUserAgents().Disallow("/members");

        return Task.CompletedTask;
    }
}

// In a startup marked [RequireFeatures("OrchardCore.Seo")]:
services.AddTransient<IRobotsHandler, MembersRobotsHandler>();
```

Allowed AI crawlers get that rule too. Handlers run in the order of their registration, and Advanced SEO registers its own in a startup with an `Order` of 10,000, so the default order is early enough. Rules from the obsolete `IRobotsProvider` are added after every handler: they reach `robots.txt`, but not the groups of the AI crawlers.

To read the file the site serves, from the static file or built, use `IRobotsFileService`.

## Breadcrumbs

With Autoroute on, a page whose path has parents, such as `/guides/garden/tools`, gets a `BreadcrumbList` node built from the published items at `/guides` and `/guides/garden`. Turn it off with **Describe breadcrumbs** in the structured data settings.

The audit's **The page has breadcrumbs** check passes when the page has this trail.

<YouTube video="seo-search-optimization-and-audits" title="Video of the breadcrumbs check and the Describe breadcrumbs setting" start={235} end={261} />

## Page audits and scores

<YouTube video="seo-page-scores" title="Video overview of page scores: the overview, the list of pages, a page's report, the editor panel and raising a score" />

The video covers the Search Optimization part, how the checks change, the **Audits** settings, the background task and the permissions.

<YouTube video="seo-search-optimization-and-audits" title="Video of Search Optimization and SEO audits: the part, the checks, breadcrumbs, the Audits settings, the background task and the permissions" />

The audit opens each published page as a crawler does, runs about forty checks, and scores the page from 0 to 100 on five lenses:

| Lens | Goal |
| --- | --- |
| **SEO** | Ranking in search results. |
| **AEO**, answer engine optimization | Being the direct answer, such as a featured snippet or a voice answer. |
| **GEO**, generative engine optimization | Being cited in AI answers, such as ChatGPT search or Perplexity. |
| **AIO**, AI Overviews optimization | Appearing in the AI summaries of search engines. |
| **LLMO**, large language model optimization | Being understood and described correctly by AI models. |

Each check names its source: Lighthouse, Google Search Central, Schema.org, the Flesch readability formulas, or the research on what generative engines cite. A check counts for one or more lenses with a weight from its severity (critical 10, major 5, minor 2, info 0.5). A lens score is the weighted share of its checks met, and a failed critical check caps it at 40. Grades are A from 90, B from 75, C from 60, D from 40 and F below. Readability is measured for English only. The scores show what to improve; they are not any search engine's ranking.

| Group | Checks |
| --- | --- |
| Crawling and indexing | HTTP status, indexable, canonical, crawlable links, link text, image alt text, viewport, page language, URL slug, HTTPS, text rendered on the server |
| Content | Title, meta description, heading structure, focus keyphrase placement and density, length, section length, readability, internal links, social cards |
| Structured data | Valid JSON-LD, required and recommended properties of the type, publisher, breadcrumb, author, data that matches the page |
| Answers | Question headings, short direct answers, lists and tables |
| Generative engines | Cited sources, statistics, quotations, sections that stand on their own, a visible date |
| AI access | AI crawlers allowed, a Markdown version, listed in llms.txt |

When audits run: a few minutes after a page is published, and in the background for pages never audited and audits older than **Audit again after (days)**. The `SEO page audits` background task runs every five minutes and audits at most **Pages per run** pages. There is no setting to turn the background audits off: disable the task in the background tasks admin instead, and choose **Content types** on the **Audits** tab so only the pages that matter are audited. A page that is unpublished, removed or marked **Exclude from audits** drops its audit, so the reports stop counting it. The audit follows redirects only while they stay on the site's own host. Each audit is a `SeoPageAudit` document with indexes for the lens scores and the failed checks. It keeps a 90-day history of scores, one point a day.

The pages are under **Content** › **SEO**:

- **Overview**: the average score of each lens, pages by grade, the issues found on the most pages, and **Audit all pages**.
- **Pages**: every audited page with its grade and lens scores, filtered by content type, grade or issue, in the admin's list or grid layout.
- **Report**: a page's lens scores, every check with its message, recommendation, evidence and source, and its history, with **Audit now**.

The content editor's **SEO** tab shows the page's latest scores with a link to the report. The **Search Optimization** part (`SearchOptimizationPart`), attached to a content type, adds the focus keyphrase, related keyphrases, target questions, a cornerstone flag, and options to leave the item out of AI files or of audits. Only the focus keyphrase, the target questions and the cornerstone flag are read by the checks; related keyphrases are kept with the page. The audit of an item with **Do not audit this page** is removed when the background task next picks the item, and **Audit now** (`SeoAdminController.AuditNow`) audits it anyway.

The **Audits** tab of the settings (`SeoAuditSettings`) sets when audits run, which content types and checks are used, and the thresholds of the content checks.

| Permission | Allows |
| --- | --- |
| **View the SEO scores and reports of pages** (`ViewSeoReports`) | The SEO pages and the score panel in the editor. The **Editor** role has it by default. |
| **Audit pages for SEO on demand** (`RunSeoAudits`) | **Audit now** and **Audit all pages**. The **Editor** role has it by default. |

**Manage the advanced SEO settings** (`ManageAdvancedSeoSettings`) includes both. `UseSeoAI` (**Ask AI to review pages and suggest SEO improvements**) is also granted to **Editor**.

To add a check, implement `ISeoCheck` and register it with `services.AddSeoCheck<TCheck>()`. A check reads the page through `SeoAuditContext` (the fetched `SeoPage` with its headings, blocks, links, images, JSON-LD and Markdown, the text statistics, the keyphrase and the thresholds) and returns a `SeoCheckResult`.

## The SEO Expert

When the AI Agent feature is on, the module adds the SEO Expert's tools, in the **Search engine optimization** category, the **SEO Expert** profile template (**Artificial intelligence** › **Profiles** › **Add profile** › **SEO Expert**) and the **SEO page agent** (`seo-page-agent`). Everything the module does can be asked for in a chat: scan a page, fix its findings, queue audits and change each settings tab. The [AI tools](../ai/tools.md#seo-expert-tools) page lists each tool with its access rule.

The SEO Expert scans and fixes in two steps:

1. **"Do an SEO scan of this page."** `auditSeoPage` audits the published page now and returns its lens scores, its findings and a fix plan. The page is the one the user is on (the admin chat window sends the ID of the content item being edited or viewed), a link the user shares (a public address, a path, `/path.md`, or the admin address of the editor or SEO report), or a content item ID. `getPageSeoReport` returns the last audit without running one.
2. **"Fix all findings."** Each finding says who can fix it (`fix.by`, from `SeoFixGuide`) and with which tools. The SEO Expert fixes the **assistant** findings at once (titles, descriptions, keyphrases, target questions, direct answers, subheadings, links, image text, schema.org values), asks for the facts behind the **assistantWithFacts** ones (sources, figures, quotes, a longer text), names the **settings** changes and asks once before making them, and says what a **person** must do for the rest, such as a slow server, a missing HTTPS redirect or a social image. It ends with a summary of the drafts it saved, with their editor links.

Its instructions forbid inventing statistics, quotes or sources, changing URLs and publishing. The SEO agent (`seo-agent`) carries the site-wide tools: sitemaps, redirects, robots.txt, schema.org setup, llms.txt, AI crawlers and IndexNow.

<YouTube video="seo-expert" title="Video of the SEO Expert: creating it, its tools, asking it, publishing a draft and who may use it" />

Its tools that write save **drafts** only: an editor reviews and publishes them. The published page never changes through them, and a draft that fails validation is not saved. The settings tools change only the arguments given, which apply to the whole site at once, and save nothing when an argument is wrong. **Audit all pages** and `queueSeoAudits` share `SeoAuditService.QueueAsync`.

## IndexNow

<YouTube video="seo-ai-crawlers-and-indexnow" title="Video of the IndexNow tab: the key, the key file, where pages are sent and when" start={311} end={409} />

The **IndexNow** tab sends the address of each public page that is published, unpublished or removed to [IndexNow](https://www.indexnow.org), which Bing, Yandex, Naver, Seznam and other engines share. Google does not take part. The addresses of one request go in one batch, after the request's work is saved, through a resilient HTTP client. The key is public by design: the site serves it at `/{key}.txt` while IndexNow is on. Nothing is sent while the site's base URL is not a public address. A send that fails (a network error or a refused key) is logged at warning level and not retried; the site keeps no list of sends.

## Products

When **Products** is enabled, `ProductStructuredDataProvider` describes a content item with a `ProductPart`, with or without the Schema.org part:

- **Type and identifiers.** The type is `Product`, unless the Schema.org part sets another one. The node gets `sku`, and, from the product feed part, `brand`, `gtin` and `mpn`.
- **One offer.** A product without variants gets an `Offer` with:
  - the price anyone pays: the sale price while a sale is on, otherwise the regular price;
  - `priceCurrency`;
  - `availability`, from the inventory providers (`InStock`, `LimitedAvailability`, `BackOrder`, `PreOrder` or `OutOfStock`);
  - `itemCondition`;
  - `priceValidUntil` when the sale has an end date.
- **Variants.** A product with variants gets an `AggregateOffer` with `lowPrice`, `highPrice` and `offerCount`.
- **No offer** when the product's price is hidden or on request, or when the product has a recurring price.

When **Reviews** is enabled, a product with approved reviews also gets an `aggregateRating`.

## Extension points

| Type | Use it to |
| --- | --- |
| `IStructuredDataProvider` | Describe your own parts or content types. Register it in a startup marked `[RequireFeatures("CrestApps.OrchardCore.Seo")]`, so it switches on with the feature. |
| `ContentPartStructuredDataProvider<TPart>` | A base class for a provider that only runs for content items with a given part. |
| `StructuredDataOptions.SelfDescribingParts` | Describe the content items of your part without the Schema.org part. |
| `IStructuredDataManager` | Build the JSON-LD document of a page, or the schema.org object of a content item for an agent (`StructuredDataPurpose.Answer`). |
| `IPageStructuredData` | Describe the current page (`MainEntity`), add nodes (`Add`, `AddJsonLd`), or turn off the page's script (`Suppressed`). |
| `JsonLd`, `JsonLdGraph` | Create, read, merge and safely write JSON-LD nodes. |
| `ILlmsTxtSectionProvider` | Add a section of links to `llms.txt` and `llms-full.txt`. |
| `IContentMarkdownProvider` | Give the Markdown of your content items' pages instead of converting their HTML. |
| `IContentMarkdownRenderer` | Get the Markdown of a content item's page. |
| `ISeoContentVisibility` | Ask whether an item is offered to search engines and AI agents, with its URL. |
| `AICrawlerOptions.Crawlers` | Add an AI crawler to the AI crawler list on the Robots page. |
| `IRobotsHandler` (Orchard Core) | Add rules or sitemaps to `robots.txt`. See [Add your own robots.txt rules](#add-your-own-robotstxt-rules). |
| `ISeoCheck`, `AddSeoCheck<TCheck>()` | Add a check to the page audit. |

```csharp
internal sealed class EventStructuredDataProvider : ContentPartStructuredDataProvider<EventPart>
{
    protected override Task BuildAsync(StructuredDataContext context, EventPart part)
    {
        context.SuggestType("Event");
        context.MainEntity["startDate"] = part.StartUtc.ToString("o");

        if (context.Purpose == StructuredDataPurpose.Page)
        {
            context.Graph.Add(JsonLd.CreateNode("Place", $"{context.BaseUrl}/#venue"));
        }

        return Task.CompletedTask;
    }
}

// In the startup marked [RequireFeatures("CrestApps.OrchardCore.Seo")]:
services.AddScoped<IStructuredDataProvider, EventStructuredDataProvider>();
services.Configure<StructuredDataOptions>(options => options.SelfDescribingParts.Add(nameof(EventPart)));
```
