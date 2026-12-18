# Advanced SEO: llms.txt, AI visibility, page scores and the SEO Expert agent — plan

Status: phases 0–8 built, with the follow-ups listed in [section 13](#13-what-was-built-2026-12-17) (2026-12-17). Builds on the Advanced SEO module (`CrestApps.OrchardCore.Seo`) and NLWeb, described in [`nlweb-structured-data-plan.md`](nlweb-structured-data-plan.md).

Inputs:

- Our module today: one feature, the structured data engine (`IStructuredDataManager`, `IStructuredDataProvider`), the Schema.org part, site settings under **Settings › Search › Search Engine Optimization › Advanced SEO**, three AI tools, the `<structured-data>` tag helper and the `structured_data` Liquid filter.
- Orchard Core's `robots.txt` (`OrchardCore.Seo`, source read at `a287fa6652`, 2026-12-17).
- The Orchard Core discussion [#20476](https://github.com/orgs/OrchardCMS/discussions/20476), "Agent discovery & search optimization" (ideas A–F, an llms.txt prototype, four open questions, and a maintainer's doubt that more than llms.txt is worth it, with WebMCP suggested instead).

---

## 0. Decisions in one table

| Question | Recommendation |
| --- | --- |
| Add llms.txt? | Yes, plus `llms-full.txt` and Markdown versions of pages. It is cheap, it is what agents and the discussion ask for, and the Markdown renderer it needs also feeds the audit and the AI agent. Be honest in the docs that the benefit is unproven: Google has said it does not use llms.txt; agents in IDEs and some answer engines do read it. |
| Copy Orchard Core's robots.txt approach? | Copy its **shape** (a fixed route, a static file wins, providers contribute, site settings drive the default provider). Do **not** copy its **contract** (providers return raw strings, concatenated in reverse registration order, no caching). llms.txt is structured Markdown, so providers contribute sections and links to a model that one writer renders, and the result is cached and invalidated when content is published. Section 2. |
| AI crawler rules | Add them to Orchard Core's own `robots.txt` through `IRobotsProvider`, which is exactly what that extension point is for. Never replace OC's robots.txt. Opt-in: no rules until the admin picks a policy. |
| Page scores | A deterministic audit engine with extensible checks (`ISeoCheck`), each check tagged with the standard it comes from and the lenses it serves (SEO, AEO, GEO, AIO, LLMO). Scores are views over the same checks, not five black boxes. AI-assessed checks are optional, marked as AI, and never change the deterministic score unless the admin turns that on. Section 6. |
| SEO Expert agent | An AI profile template plus read tools (page report, page Markdown, site overview, find pages) and draft-only write tools, reached from the page report and the editor. It uses the existing AI chat, never a second chat UI. Section 7. |
| Rename the module? | **Keep `CrestApps.OrchardCore.Seo` and "Advanced SEO".** Section 9 has the reasons and the alternative if you still want a new display name. |
| Features | Keep **one feature** (your 2026-11-02 rule). Each public output (llms.txt, Markdown pages, AI crawler rules, IndexNow) is a setting that is off until turned on. AI parts are a `[RequireFeatures("CrestApps.OrchardCore.AI")]` startup. |
| PRs | One branch and one PR for sections 1–8, a commit per phase (section 11). The external data integrations (section 8.4) are a later plan. |

---

## 1. Where the module stands, and the gaps

| Area | Today | Gap |
| --- | --- | --- |
| Structured data | Publisher, `WebSite`, `SearchAction`, Schema.org part with Google required/recommended hints, products and reviews, code API, AI tools. | No `BreadcrumbList`; no author `Person` node; no default `Article`/`BlogPosting` mapping offered when a blog recipe runs; no check that the data matches what the page shows. |
| Agent discovery | NLWeb `/ask` and the MCP `ask` tool; WebMCP for signed-in users. | No llms.txt, no Markdown pages, nothing advertises the NLWeb or MCP endpoints to an agent that lands on the site. |
| Crawler access | Orchard Core's robots.txt settings (allow all, disallow admin, free text). | No AI crawler policy; admins must know the user agents and the robots.txt group syntax. |
| Freshness signals | Sitemaps (Orchard Core). | No IndexNow, so Bing (and Copilot, which uses Bing's index) learns about changes only on the next crawl. |
| Measurement | None. | No page score, no list of problems, no trend, nothing that tells an editor what to fix. |
| Help to fix | Three configuration tools for schema.org. | No agent that reads a page and suggests better content. |

---

## 2. Orchard Core's robots.txt, and what llms.txt should take from it

### 2.1 How robots.txt works in Orchard Core

| Piece | Where | What it does |
| --- | --- | --- |
| Route | `OrchardCore.Seo/Startup.cs` `Configure` | Maps `/robots.txt` and `/robots.txt/{**robotsPath}` to a pipeline that runs `RobotsMiddleware`. |
| Static file wins | `Services/RobotsMiddleware.cs` | If `IStaticFileProvider` has a `robots.txt`, it calls `_next` so the static file middleware serves it. |
| Providers | `OrchardCore.Seo.Abstractions/IRobotsProvider.cs` | `Task<string> GetContentAsync()`. The middleware calls every provider in **reverse** registration order, trims each string, skips empty ones and joins them with new lines. |
| Default provider | `Services/SiteSettingsRobotsProvider.cs` | Writes `User-agent: *`, `Disallow: /{AdminUrlPrefix}` and the free-text `AdditionalRules` from `RobotsSettings`. |
| Settings | `RobotsSettings` (site settings) + `RobotsSettingsDisplayDriver` | Settings › Search › SEO › Robots. |
| Output | `text/plain`, status reset to 200 without clearing headers set by other middleware. | No caching headers, no ETag, built on every request. |

### 2.2 Is it a good approach for llms.txt?

| Keep | Why |
| --- | --- |
| A fixed, tenant-relative route | Agents look for `/llms.txt` at the site root, like crawlers look for `/robots.txt`. |
| A static file wins | An admin can always override the generated file by dropping a file in the theme or `wwwroot`. Same rule, same expectation. |
| Providers contribute, a site settings provider is the default | Other modules can add to the file without the SEO module knowing them (Products could add a catalog section, Knowledge Base its articles, NLWeb its endpoints). |

| Change | Why |
| --- | --- |
| Providers contribute **structured** sections, not strings | llms.txt has a grammar: one H1, an optional blockquote summary, optional free paragraphs, then H2 sections of `- [name](url): notes` links, with a special `## Optional` section. Strings concatenated in reverse order cannot merge into the same section, order sections, de-duplicate URLs or keep the H1 first. |
| Explicit `Order` on sections | Registration order is an accident of startups. |
| Cache with invalidation | robots.txt is a few lines from settings. llms.txt runs content queries. Cache the result per tenant and culture, keyed by an `ISignal` token that a content handler fires on publish, unpublish and remove, and the settings driver fires on save. Send `ETag`, `Last-Modified` and `Cache-Control: public, max-age=…`. |
| A minimal API endpoint, not a middleware pipeline | `routes.MapGet("/llms.txt", …)` with the static file check first does the same with less machinery and gets endpoint metadata (rate limits, output cache) for free. |
| Visibility filtering is the engine's job, not each provider's | Every provider gets the same rule (section 3.4), so no provider can leak a draft or a members-only page. |

### 2.3 AI crawler rules use the robots.txt approach as it is

Our module registers an `IRobotsProvider` (in a `[RequireFeatures("OrchardCore.Seo")]` startup) that writes one `User-agent:` group per blocked or allowed AI crawler. That is the intended use of the extension point and keeps Orchard Core's file, its static file override and its settings working. Section 4.

### 2.4 Upstream

The llms.txt prototype in the discussion (`OrchardCore.Seo.LlmsTxt`) may land in Orchard Core. To avoid two llms.txt files:

1. Build ours on the provider model in section 3, with the contracts in `CrestApps.OrchardCore.Seo.Abstractions`.
2. Offer upstream the structured provider contract (`ILlmsTxtSectionProvider` or OC's own name) in a comment on #20476, since the prototype's design has no extension point.
3. If Orchard Core ships llms.txt, our endpoint steps aside (a startup check on OC's feature) and our providers contribute to OC's file instead, the way our AI crawler rules contribute to OC's robots.txt.

---

## 3. llms.txt, llms-full.txt and Markdown pages

### 3.1 What we publish

| URL | Content | Spec |
| --- | --- | --- |
| `/llms.txt` | H1 site name, `>` summary, optional intro paragraphs, H2 sections of links with notes, `## Optional`. Each link points at the page's Markdown version when Markdown pages are on, otherwise at the page. | [llmstxt.org](https://llmstxt.org) (proposed by Jeremy Howard, 2024) |
| `/llms-full.txt` | The same sections, with the full Markdown of each listed page under its link. Capped by item count and size (settings, defaults 200 items / 2 MB); streamed. | Convention started by docs platforms (FastHTML, Mintlify) |
| `{page-url}.md` and `Accept: text/markdown` on the page URL | The page's main content as Markdown, with YAML front matter (title, canonical URL, culture, published and modified dates as ISO 8601 machine values, schema.org type, description). | llmstxt.org recommends `.md` next to each page |
| `<link rel="alternate" type="text/markdown" href="….md">` in the page head, and a `Link:` header on the HTML response | Lets an agent find the Markdown from the page. | Discussion idea B |
| `Link: </llms.txt>; rel="describedby"` (optional) | Points agents from any page to the site index. | Discussion idea B |

Dates in front matter are machine formats, an allowed exception to the "never show UTC" rule.

### 3.2 Contracts (`Seo.Abstractions`)

```csharp
public interface ILlmsTxtSectionProvider
{
    // Adds sections and links; the builder merges sections with the same key.
    Task ContributeAsync(LlmsTxtBuildContext context);
}

public sealed class LlmsTxtBuildContext
{
    public string Culture { get; }
    public LlmsTxtVariant Variant { get; }          // Index or Full
    public LlmsTxtDocument Document { get; }        // Title, Summary, Paragraphs, Sections
    public ILlmsTxtVisibility Visibility { get; }   // the one inclusion rule (3.4)
    public CancellationToken CancellationToken { get; }
}

public sealed class LlmsTxtSection
{
    public string Key { get; init; }     // merge key, such as "type:BlogPost" or "agents"
    public string Title { get; set; }
    public int Order { get; set; }
    public bool Optional { get; set; }   // rendered under "## Optional"
    public IList<LlmsTxtLink> Links { get; }
}

public sealed record LlmsTxtLink(string Title, string Url, string Notes, string ContentItemId, DateTime? ModifiedUtc);
```

`IContentMarkdownRenderer` (section 3.5) and `ILlmsTxtVisibility` live there too, so Products, Knowledge Base and Learning can add sections without referencing the module.

### 3.3 Built-in providers

| Provider | Adds |
| --- | --- |
| `SiteSettingsLlmsTxtProvider` | Title (site name by default), summary, intro paragraphs (Markdown text area), and the sections configured in settings: manual picks (content item picker, in order) and content type sections (the N most recently modified published items, N per section). Mirrors the prototype in the discussion. |
| `MenuLlmsTxtProvider` | Optional: the main menu as the first section, because a site's menu is the editor's own statement of what matters. |
| `AgentEndpointsLlmsTxtProvider` | When NLWeb is enabled and anonymous `/ask` is allowed: an "Ask this site" section with the endpoint and a one-line usage note. When the MCP server allows anonymous access: its URL. Answers discussion idea F with what we already have. |
| Products, Knowledge Base, Learning (in their own `[RequireFeatures("CrestApps.OrchardCore.Seo")]` startups, later) | A catalog, the knowledge base categories, the course catalog. |

### 3.4 One inclusion rule

An item is listed or served as Markdown only when **all** hold (checked once in `ILlmsTxtVisibility`):

- published, latest version;
- an anonymous user may view it (`IAuthorizationService` with an anonymous principal and `CommonPermissions.ViewContent`, so Content Access Control and Contents permissions are honored);
- not `noindex`/`none` in the SEO part, not "render disabled", not excluded from the sitemap;
- not excluded in the llms.txt settings (global exclusions by type or item) or on the item (part setting, 3.6);
- has a resolvable URL (`ContentItemUrlResolver`, which we already have), canonical when the SEO part sets one.

Links are de-duplicated by URL; filtered items do not count toward a section's limit; translations are labelled with their culture, and with Content Localization each culture gets its own file at `/{culture}/llms.txt` only if the site uses culture URL prefixes, otherwise the default culture's file links the others.

Tenants with a URL prefix serve `/{prefix}/llms.txt`. Agents look at the host root, so the docs say so plainly.

### 3.5 Markdown versions of pages (answers the discussion's question 3)

The discussion asks whether to convert rendered HTML or render from parts. Do both, in this order:

1. **A Markdown display type is the override.** `Content-{Type}.Markdown` and `{Part}.Markdown` shape alternates (Liquid or Razor) let a theme or module write the Markdown exactly.
2. **Source Markdown when the body is Markdown.** `MarkdownBodyPart` returns its source.
3. **HTML conversion otherwise.** Render the item's `Detail` display (no layout, no menus, no footer), then convert the HTML to Markdown with an AngleSharp-based converter that keeps headings, lists, tables, links (absolute URLs), images (alt and absolute URL), code and block quotes, and drops scripts, forms and widgets.

`IContentMarkdownRenderer.RenderAsync(ContentItem, MarkdownRenderOptions)` runs that chain. The audit (section 6) and the agent's page tool (section 7) use the same renderer, so the agent reads the same text an answer engine gets.

**Building block:** the HTML-to-Markdown converter belongs in CrestApps.Core (`CrestApps.Core.AI.Markdown` already has Markdown normalization, and the web crawler's `HtmlIngestionDocumentReader` would gain from it). Plan: add `IHtmlToMarkdownConverter` to CrestApps.Core and publish a preview; if that would hold up this work, put it in `CrestApps.OrchardCore.Seo.Core` with an `internal` surface and move it in the next Core bump. Decision 5 in section 12.

Endpoint behavior: `.md` URLs are matched by an endpoint that strips `.md`, resolves the route through Autoroute/Alias (`IAutorouteEntries`) and serves `text/markdown; charset=utf-8`; `Accept: text/markdown` is honored by a small middleware on routable content only (never admin or API). Both send `Vary: Accept`, `ETag`, `Last-Modified`, and `X-Robots-Tag: noindex` so search engines do not index the Markdown copy as duplicate content.

### 3.6 Settings and the per-item part

`LlmsTxtSettings` (site settings, new tab **llms.txt** in the Advanced SEO settings group):

| Setting | Default |
| --- | --- |
| Publish `/llms.txt` | off |
| Publish `/llms-full.txt` | off |
| Serve Markdown pages (`.md` and `Accept`) | off |
| Advertise Markdown with `<link>` and `Link` headers | on when Markdown pages are on |
| Title, summary, intro paragraphs | site name, empty, empty |
| Sections (manual picks, content types, limit, optional flag, order) | none; the admin adds them, with "Add all listable types" as a one-click start |
| Global exclusions (types, items) | none |
| Full file caps (items, size) | 200, 2 MB |
| Cache lifetime | 1 hour (invalidated earlier by publish) |

The admin page has a **live preview** of the file from the unsaved settings (a POST that runs the builder without saving), like the prototype.

Per item: a new optional part, **Search Optimization part** (`SearchOptimizationPart`, section 6.6), carries "Exclude from llms.txt and Markdown", alongside the audit fields. No second part for llms.txt.

### 3.7 Recipes, deployment, AI

- `LlmsTxtSettings` goes through the `Settings` recipe step, with a schema in `Recipes/` like `StructuredDataSettingsSchema`, and a deployment step "Advanced SEO settings" that exports all four settings objects (structured data, llms.txt, AI crawlers, IndexNow).
- AI tool `configureLlmsTxt` (read and change the settings, preview the result).

---

## 4. AI crawler controls (discussion idea D, and its question 4)

### 4.1 Model

`AICrawlerCatalog` in `Seo.Core`: the known crawlers, each with its user agent token, owner, purpose and docs link. Purposes:

| Purpose | Meaning | Examples (kept current in code, extensible by `AICrawlerOptions`) |
| --- | --- | --- |
| **AI search** | Fetches pages to cite them in answers | `OAI-SearchBot`, `Claude-SearchBot`, `PerplexityBot` |
| **User-triggered fetch** | Fetches a page because a person asked an assistant to | `ChatGPT-User`, `Claude-User`, `Perplexity-User`, `MistralAI-User` |
| **AI training** | Collects pages to train models | `GPTBot`, `ClaudeBot`, `CCBot`, `meta-externalagent`, `Bytespider`, `Amazonbot` |
| **AI use tokens** (not crawlers) | Opt-out tokens honored by a search crawler | `Google-Extended`, `Applebot-Extended` |

### 4.2 Settings (`AICrawlerSettings`, tab **AI crawlers**)

- Policy per purpose: *No rule* (default) / *Allow* / *Disallow*; per-crawler override; extra disallowed paths for allowed crawlers.
- Presets: "Allow AI search, block training" (the common choice), "Allow all AI", "Block all AI".
- Optional `Content-Signal` line (Cloudflare's content signals, `search=`, `ai-input=`, `ai-train=`), off by default, explained as a non-standard signal.
- Preview of the full robots.txt as it will be served (OC's lines plus ours).

**Answer to question 4: opt-in.** A default that blocks silently costs a site its AI visibility; a default that allows is the same as no rule. So nothing is written until the admin picks.

### 4.3 Output

The `IRobotsProvider` writes one group per crawler, each separated by a blank line (`User-agent: GPTBot` / `Disallow: /`), and `Allow: /` groups only where the admin's `*` rules would otherwise block. Docs say plainly that robots.txt is a request, not enforcement. A later, optional step (section 8.4) adds server-side blocking by user agent with verified IP ranges where crawlers publish them.

The audit (section 6) warns when a page aims at AI visibility but robots.txt blocks AI search crawlers, and when the static robots.txt override hides these rules.

---

## 5. Structured data gaps (discussion idea C)

Most of idea C is built (the discussion's author noted it). Remaining:

| Item | How |
| --- | --- |
| `BreadcrumbList` | `BreadcrumbStructuredDataProvider`: from the List part container chain, then the Taxonomy term, then the Autoroute path segments that resolve to items; a theme can replace it through `IPageStructuredData`. Was "breadcrumb providers" in NLWeb phase 6. |
| Author `Person` | From the item's owner (display name, profile URL when the Users profile is public) or a mapped field; `author` and `publisher` on `Article`-family nodes. Feeds the E-E-A-T checks. |
| `dateModified`/`datePublished` | Always on `CreativeWork` nodes from the item's dates. |
| Defaults for common types | When a content type is created from the Blog or Agency recipes, or when the admin adds the Schema.org part, suggest `BlogPosting`/`Article`/`WebPage` mappings (the `SchemaOrgSuggestions` rules already exist; add "apply suggested" in one click and in the AI tool). |
| `FAQPage` and `HowTo` | Keep them available, but the docs and the audit say that Google shows FAQ rich results only for well-known government and health sites since 2023 and removed HowTo rich results; the markup still helps answer engines. |
| Data matches the page | A check (6.3, S07) compares `name`, `headline` and `description` with the page's visible text. |

---

## 6. Page audit and scores

### 6.1 The five lenses, defined

These terms overlap and none has an official standard. We define them once and tag every check with the lenses it serves; the lens score is the weighted result of its checks.

| Lens | Goal | Main signals |
| --- | --- | --- |
| **SEO** (search engine optimization) | Rank in classic search results | Crawlable and indexable, titles and descriptions, content quality, links, structured data, Core Web Vitals |
| **AEO** (answer engine optimization) | Be the direct answer: featured snippets, "People also ask", voice assistants | Question headings, a short direct answer under each, lists and tables, FAQ structure |
| **GEO** (generative engine optimization) | Be cited in generative answers (ChatGPT search, Perplexity, Copilot) | Citations, statistics and quotations with sources, clear self-contained sections, fluency, authority (from the GEO study, Aggarwal et al., KDD 2024) |
| **AIO** (AI Overviews optimization) | Appear in Google's AI Overviews and AI Mode | Google indexability plus AEO and GEO signals, freshness |
| **LLMO** (large language model optimization) | Be understood and represented correctly by models | Entity clarity (Organization, `sameAs`, author), AI crawler access, server-rendered text, llms.txt and Markdown pages, consistent facts across pages |

### 6.2 Engine (`CrestApps.OrchardCore.Seo.Core`, contracts in `Seo.Abstractions`)

```csharp
public interface ISeoCheck
{
    string Id { get; }                       // "content.title-length"
    SeoCheckCategory Category { get; }       // Technical, Content, StructuredData, Answer, Generative, AIAccess, Performance
    SeoLens Lenses { get; }                  // flags: Seo | Aeo | Geo | Aio | Llmo
    SeoCheckSeverity Severity { get; }       // Critical, Major, Minor, Info
    SeoCheckSource Source { get; }           // the standard: name + URL ("Lighthouse: document-title", "Google rich results: Article")
    bool RequiresAI { get; }
    bool AppliesTo(SeoAuditContext context);
    ValueTask<SeoCheckResult> EvaluateAsync(SeoAuditContext context);
}

public sealed class SeoCheckResult
{
    public double Score { get; init; }       // 0..1, partial credit allowed
    public SeoCheckStatus Status { get; init; } // Passed, Warning, Failed, NotApplicable
    public string Message { get; init; }     // localized, what is wrong
    public string Recommendation { get; init; } // localized, how to fix
    public IReadOnlyList<SeoEvidence> Evidence { get; init; } // the text, element or value found
}
```

- `services.AddSeoCheck<TCheck>()` registers a check. Products (offer, GTIN, availability), Learning (`Course`), Knowledge Base and Reviews add their own in `[RequireFeatures]` startups.
- `SeoAuditContext` is built once per page: the content item, `SeoAspect`, the structured data graph from `IStructuredDataManager`, the fetched page (status, headers, timing, an AngleSharp `IDocument`), the Markdown and its text statistics, site facts (parsed robots.txt, sitemap URLs, llms.txt result) and the item's focus keyphrase and target questions.
- Page source: an HTTP GET of the **public URL on the tenant's own host** as an anonymous client (`IHttpClientFactory`, bounded response size and timeout, the host checked against the tenant's base URL so the fetch can never be pointed elsewhere). This sees exactly what crawlers see: the theme, the head tags, the status and the headers. For a draft in the editor, the context uses the item's rendered `Detail` display and the content model instead, and checks that need the full page say "not applicable to drafts".
- Text statistics: `TextStatistics` (words, sentences, syllables, paragraphs, passive voice for English) with `IReadabilityFormula` per culture: Flesch Reading Ease and Flesch–Kincaid for English first; Amstad (German), Fernández-Huerta (Spanish) and Kandel–Moles (French) as further formulas. Cultures without a formula skip the readability checks.
- Thresholds are settings with defaults, overridable per content type in the Search Optimization part settings (a landing page and a blog post need different lengths).

### 6.3 The checks

Initial set; the Source column is what the docs cite next to each result.

**Technical (crawl and index)**

| Id | Check | Severity | Lenses | Source |
| --- | --- | --- | --- | --- |
| T01 | Page answers 200 at its canonical URL | Critical | all | Lighthouse `http-status-code` |
| T02 | Not `noindex` (meta or `X-Robots-Tag`) unless intended | Critical | all | Lighthouse `is-crawlable` |
| T03 | Not blocked by robots.txt for Googlebot, Bingbot and `*` | Critical | SEO, AIO | Google robots.txt spec |
| T04 | Canonical present, absolute, same host, resolves to 200 | Major | SEO, AIO | Lighthouse `canonical` |
| T05 | `hreflang` present, valid and reciprocal for localized items | Major | SEO | Lighthouse `hreflang` |
| T06 | In the sitemap when indexable, absent when `noindex` | Minor | SEO | Google sitemaps guide |
| T07 | Links are crawlable (`href`, not `javascript:`) | Minor | SEO, LLMO | Lighthouse `crawlable-anchors` |
| T08 | Link text is descriptive ("click here" flagged) | Minor | SEO, GEO | Lighthouse `link-text` |
| T09 | Images have meaningful `alt` | Minor | SEO, LLMO | Google Images best practices |
| T10 | Viewport meta present | Major | SEO | Lighthouse `viewport` |
| T11 | `<html lang>` matches the item's culture | Minor | SEO, LLMO | WCAG 3.1.1 |
| T12 | URL slug short, lowercase, hyphenated | Info | SEO | Google URL structure guide |
| T13 | HTTPS, no mixed content | Major | SEO | Google page experience |
| T14 | Main text is in the server HTML (not built by script) | Major | LLMO, GEO, AIO | Most AI crawlers do not run JavaScript |
| T15 | Internal links on the page resolve (no 4xx, at most one redirect) | Minor | SEO | Google Search Essentials |

**Content (on-page)**

| Id | Check | Severity | Lenses | Source |
| --- | --- | --- | --- | --- |
| C01 | Title present, 30–60 characters, unique on the site, keyphrase near the start | Major | SEO, AIO | Lighthouse `document-title`; Google title links guide |
| C02 | Meta description present, 70–160 characters, unique, contains keyphrase | Minor | SEO | Lighthouse `meta-description` |
| C03 | One H1; headings in order without skipped levels | Minor | SEO, AEO, LLMO | WCAG 1.3.1; common SEO practice |
| C04 | Keyphrase in H1, first paragraph, slug and one subheading | Minor | SEO | Yoast / Rank Math conventions |
| C05 | Keyphrase density 0.5–3%; above 3% fails as stuffing | Major (stuffing) | SEO, GEO | Google spam policies (keyword stuffing); GEO study |
| C06 | Text length at least the type's minimum (default 300 words) | Minor | SEO, GEO | Common practice; thin content guidance |
| C07 | No section over 300 words without a subheading | Minor | SEO, AEO, GEO | Readability practice |
| C08 | Readability: Flesch Reading Ease ≥ 60 (English) or the culture's formula; fewer than 25% of sentences over 20 words; paragraphs ≤ 150 words; passive voice ≤ 10% | Minor | SEO, GEO, AEO | Flesch (1948); Kincaid et al. (1975) |
| C09 | At least one internal link out, and at least one page links here (orphan check, site level) | Minor | SEO, LLMO | Google link guidance |
| C10 | Open Graph and Twitter card: title, description, image ≥ 1200×630 | Minor | SEO | Open Graph protocol |
| C11 | Duplicate title or description elsewhere on the site | Minor | SEO | Lighthouse; Search Console coverage |
| C12 | Modified within the type's freshness window (time-sensitive types only) | Info | AIO, GEO | Freshness signals |

**Structured data**

| Id | Check | Severity | Lenses | Source |
| --- | --- | --- | --- | --- |
| S01 | JSON-LD parses and has one `@graph` | Major | SEO, AIO, LLMO | schema.org |
| S02 | Google **required** properties of the type present | Major | SEO, AIO | Google rich results docs (from `SchemaOrgSuggestions`) |
| S03 | Google **recommended** properties present | Minor | SEO, AIO | Same |
| S04 | Publisher `Organization` with logo and `sameAs` | Minor | LLMO, GEO | Google Organization docs |
| S05 | `BreadcrumbList` present | Minor | SEO | Google Breadcrumb docs |
| S06 | Author `Person` on articles | Minor | GEO, LLMO | Google Article docs; E-E-A-T |
| S07 | Structured data matches visible text (name, headline, description) | Major | SEO | Google structured data guidelines |

**Answer readiness (AEO)**

| Id | Check | Severity | Lenses | Source |
| --- | --- | --- | --- | --- |
| A01 | Question-shaped subheadings, or the item's target questions appear as headings | Minor | AEO, AIO | Featured snippet practice |
| A02 | A direct answer of 40–60 words right after the question heading or at the top | Major | AEO, AIO, GEO | Featured snippet practice |
| A03 | Steps and comparisons use lists and tables | Minor | AEO, AIO | Same |
| A04 | Definitional pages open with "X is …" | Info | AEO, LLMO | Same |
| A05 | Each target question is answered on the page | Major | AEO, GEO | AI-assessed (optional) |

**Generative readiness (GEO)**

| Id | Check | Severity | Lenses | Source |
| --- | --- | --- | --- | --- |
| G01 | Cites sources (outbound links to other domains in the text) | Minor | GEO | GEO study: "Cite sources" |
| G02 | Statistics with a source nearby | Minor | GEO | GEO study: "Statistics addition" |
| G03 | Quotations attributed to a person or organization | Info | GEO | GEO study: "Quotation addition" |
| G04 | Sections stand alone: each H2 section 100–300 words, no "as mentioned above" | Minor | GEO, LLMO | Retrieval chunking practice |
| G05 | Author byline and date visible on articles | Minor | GEO, LLMO | Google "who, how, why" guidance; E-E-A-T |
| G06 | Not a near-duplicate of another page (shingles; embeddings when an AI data source indexes the site) | Major | SEO, GEO | Google duplicate content guidance |
| G07 | Clear and fluent writing | Minor | GEO | AI-assessed (optional); GEO study: "Fluency" |

**AI access**

| Id | Check | Severity | Lenses | Source |
| --- | --- | --- | --- | --- |
| X01 | AI search and user-fetch crawlers are not blocked | Major | GEO, LLMO, AIO | Section 4 catalog |
| X02 | Markdown version available and advertised | Info | LLMO | llmstxt.org |
| X03 | Listed in llms.txt (when llms.txt is on and the item is eligible) | Info | LLMO | llmstxt.org |
| X04 | llms.txt is valid (site level: one H1, links resolve) | Minor | LLMO | llmstxt.org |

**Performance** (only with data, section 8.4): LCP ≤ 2.5 s, INP ≤ 200 ms, CLS ≤ 0.1 at the 75th percentile from CrUX field data, or the PageSpeed Insights lab score when there is no field data. Without data the category is left out, never scored zero.

### 6.4 Scoring

- Check weight by severity: Critical 10, Major 5, Minor 2, Info 0.5.
- Category score = 100 × Σ(weight × score) / Σ(weight) over the checks that apply.
- Lens score = the same formula over the checks tagged with that lens. **Overall** = the SEO lens; the dashboard shows all five side by side.
- A failed Critical check caps the lenses it serves at 40 (a `noindex` page cannot be "B" for SEO).
- Grades: A ≥ 90, B ≥ 75, C ≥ 60, D ≥ 40, F < 40.
- AI-assessed checks are shown with an "AI" badge and their own score; they count toward the lens scores only when the admin turns on **Include AI checks in scores**. The deterministic score stays reproducible.
- The page says plainly that this is **not** Google's ranking and that no tool can know it.
- Admins can turn checks off and change thresholds; the saved audit keeps the check set's version, so a change of rules shows as such in the trend instead of a sudden drop.

### 6.5 When audits run, and storage

- **On publish:** a content handler marks the item as needing an audit; a deferred task audits it after the response (published items only).
- **Background task** "SEO audits" (`BackgroundTaskTelemetry`, `BackgroundWorkPacer`, a distributed lock): audits items marked dirty, then those older than the re-audit interval (default 7 days), then site-level checks (robots.txt, llms.txt, sitemap, duplicate titles, orphans). Paced, with a per-run cap.
- **On demand:** "Audit now" on a page, bulk action on the list, and the editor panel (draft mode).
- Storage: `SeoPageAudit` documents in a catalog (latest audit per item and culture, with all check results) and a `SeoPageAuditIndex` (content item id, culture, content type, URL, overall and lens scores, grade, counts by severity, audited date, check set version, needs-audit flag). History: one `SeoScoreSnapshot` per item per day kept for the trend, pruned by an `IRetentionPolicy` (default 400 days). Site-level results go in a single `SeoSiteAudit` document.

### 6.6 Search Optimization part (optional, per content type)

`SearchOptimizationPart` carries what only an editor knows:

- focus keyphrase and related keyphrases;
- target questions (for AEO checks and the agent);
- "cornerstone" flag (stricter length and link thresholds);
- exclude from llms.txt and Markdown pages;
- exclude from audits.

Its settings carry the per-type thresholds. Types without the part are still audited with the defaults; the keyphrase checks then say "add a focus keyphrase" instead of failing.

### 6.7 Admin UI

Menu: **Content › SEO** with *Overview* and *Pages* (decision 2); settings stay under **Settings › Search › Search Engine Optimization › Advanced SEO** as tabs: Structured data, llms.txt, AI crawlers, IndexNow, Audits.

| Page | Contents | Rules it follows |
| --- | --- | --- |
| Overview | Site lens scores and grades with the trend, grade distribution, the top issues by number of pages (each links to the Pages list filtered by that issue), site-level checks (robots.txt, llms.txt, sitemap), last audit run | Dates through `ILocalClock`; charts through the Reports chart components, not a new chart library |
| Pages | Every audited page: title, type, culture, overall grade, lens scores, issues, audited date; filters by type, grade, lens, issue, culture; search; bulk "Audit now" and "Improve with AI" | `<admin-list>` with `AdminListContext<SeoPageAuditEntry>`, rows from a display driver with `SummaryAdmin` and `SummaryAdminGrid`, filters in `ToolbarActions` |
| Page report | Lens gauges, checks grouped by category with status, evidence, how to fix and the source link; history chart; "Audit now", "Open in editor", "Improve with AI" | `<breadcrumb>`; ocat cards |
| Editor panel | A collapsible SEO card on the content editor: the score for the current draft (on a button press and debounced on change), failed checks with how to fix, Google snippet and social card previews, "Improve with AI" | A content display driver on the edit display, so every type gets it; hidden from users without `ViewSeoReports` |

Permissions: `ManageAdvancedSeoSettings` (exists), `ViewSeoReports`, `RunSeoAudits`, `UseSeoExpertAgent`.

### 6.8 Reports and notifications

- Data set **SEO page audits** (`IndexedReportDataSet` over `SeoPageAuditIndex`) so users build their own reports and dashboards in the Report Builder, and the CSV, Excel and PDF exports come for free.
- Notification types **SEO score dropped** (an item fell below a grade threshold, to its owner) and **Site SEO issue** (a Critical site-level check failed, to `ManageAdvancedSeoSettings` holders), through the Notifications building block.
- Workflow event **SEO audit completed** (item, scores), so a site can, for example, create a ticket for an F page.

---

## 7. The SEO Expert agent

(The request said "SEO Export agent"; this plan reads it as "SEO Expert agent". Section 12 asks to confirm.)

### 7.1 What it does

1. Reads a page the way an answer engine does (its Markdown, head tags, structured data) together with the deterministic audit.
2. Explains the score in plain language and ranks the fixes by impact.
3. Suggests concrete content changes: a better title and description, a direct-answer paragraph for each target question, missing subheadings, sections to split, FAQ entries, internal links to add (from the site's own pages), schema.org properties to map, alt text for images.
4. Applies accepted suggestions **to a draft** for an editor to review and publish. It never publishes.
5. Works site-wide on request: "Which ten pages would gain most?", "Fix the meta descriptions of all blog posts".

### 7.2 Pieces

| Piece | Where | Notes |
| --- | --- | --- |
| Profile template `seo-expert-agent.md` | `Seo/Templates/Profiles/` (only when AI is enabled) | System prompt with the lens definitions, the check ids and their sources, and the rules in 7.4. Selectable tools preset. |
| Prompt template `seo-content-review.md` | `Seo/Templates/Prompts/` | One-shot review with a JSON response schema, used by "Improve with AI" and the AI-assessed checks. |
| Read tools | AI startup | `getPageSeoReport` (audit JSON for an item or URL), `getPageMarkdown` (3.5 renderer output plus head tags and JSON-LD), `getSiteSeoOverview`, `findSeoPages` (filters: grade, lens, issue, type, culture), `suggestInternalLinks` (related published pages through the site's search index, or vector search when an AI data source indexes the site). The existing `getSchemaOrgOptions` stays. |
| Draft tools | AI startup | `updateSeoMetadata` (title, description, social image on the SEO part), `updateSearchOptimization` (keyphrase, target questions), `proposeContentEdit` (writes a new **draft** of the body part or a field with the suggested text and returns the editor link), plus the existing `configureContentTypeSchemaOrg`. |
| Image alt text | Draft tool `suggestImageAltText` | Needs a deployment with image input (vision); skipped with a clear message otherwise. |
| UI entry points | Page report, Pages list bulk action, editor panel | "Improve with AI" opens the admin AI chat with this profile and the item as context; the one-shot review shows suggestions as cards with **Apply to draft** and **Dismiss**. No second chat UI. |

Per the rule from #1590, tools do not check the caller's permissions. Access is controlled where they are attached: the tools are attached to this profile only (not selectable on public profiles by default), and the profile and the UI entry points require `UseSeoExpertAgent`; the draft tools additionally require the user's own edit permission on the item, checked by the UI entry point that passes the item.

### 7.3 Suggestion format

```json
{
  "checkId": "A02",
  "area": "body",
  "current": "…",
  "suggested": "…",
  "why": "Answer engines quote a 40–60 word answer under the question.",
  "lenses": ["AEO", "AIO", "GEO"],
  "impact": "high",
  "needsSource": false
}
```

Stored with the audit (last review per item), so the report keeps showing them and a later audit marks them resolved.

### 7.4 Guardrails in the prompt and in code

- Never invent statistics, quotes, citations, prices or facts. When a GEO fix needs a statistic or a source, the suggestion says what kind is needed and sets `needsSource: true`.
- Never stuff keywords; suggestions are re-checked by the deterministic checks before they are shown (a title the agent proposes must pass C01 and C05).
- Never touch the published version; never change URLs (that is a redirect decision for a person).
- Keep the site's voice: the profile reads the site's AI persona when the Personas feature is on.
- Every run is metered by AI usage metering; bulk runs have a per-run item cap and show the estimated cost before they start.

### 7.5 Batch

"Improve with AI" on many pages queues the reviews to the background task (one item at a time, paced, capped), and the results show up on the Pages list as a "Suggestions" column. Nothing is applied in bulk without a person pressing Apply on each, or on a reviewed list.

---

## 8. Other improvements

### 8.1 IndexNow (discussion idea E)

- Settings: enabled (off), key (generated, a public value by design), endpoint (`api.indexnow.org`, shared by Bing, Yandex, Naver, Seznam and Yep; Google does not take part).
- `/{key}.txt` served by an endpoint.
- A content handler queues the URL on publish, unpublish and remove (only items that pass the inclusion rule, or that just stopped passing it); a background task sends batches (up to 10,000 URLs per request) with retries through a resilience pipeline. Telemetry counts sent and failed without URLs on metrics.
- Note in docs: Google retired its sitemap ping in 2023; sitemaps and IndexNow are what remain.

### 8.2 404 monitor and redirects

- Log 404s on front-end routes (path, count, first and last seen, referrer host), aggregated in memory and flushed on a timer; never per request writes.
- A Pages-style list with "Create redirect", which creates an Orchard Core **URL Rewriting** rule (no second redirect engine). The agent can suggest the target by matching the missing path to a live page.
- When an item's Autoroute path changes, offer to create the redirect from the old path (a content handler sees both).

### 8.3 Public WebMCP tools (the maintainer's suggestion)

Our WebMCP module serves signed-in users. Add an opt-in **public** tool set for anonymous visitors' browser agents: site search and the NLWeb `ask`. It answers the Orchard Core maintainer's comment with what we already have, and the llms.txt agent section lists it.

### 8.4 External data (a later plan)

Listed here so the design leaves room for them; they need outside accounts and are not in this PR.

| Item | Source | Use |
| --- | --- | --- |
| Core Web Vitals | CrUX API / PageSpeed Insights API (API key) | The Performance category |
| Search queries, clicks, impressions, position per page | Google Search Console API, Bing Webmaster API, through the **Data Connectors** building block (OAuth), not a private token store | Pages list columns, the agent's "which queries does this page almost rank for" |
| AI visibility tracking | Tracked questions run on a schedule against configured AI deployments with web search; record whether the site is mentioned or cited, where, and competitors | An "AI visibility" trend per question, the true GEO/LLMO outcome measure. Labelled as a sample: answers vary run to run |
| AI crawler hits | Middleware counts requests by AI user agent (catalog in 4.1) per day and path group, in memory, flushed on a timer; optional IP range verification | Shows which AI crawlers read which pages, llms.txt and the Markdown copies |
| Server-side AI crawler blocking | Middleware returning 403 to disallowed crawlers that ignore robots.txt | Off by default; spoofable user agents explained |

---

## 9. Naming: keep "Advanced SEO"

| Option | Verdict |
| --- | --- |
| Keep `CrestApps.OrchardCore.Seo` / "Advanced SEO" | **Recommended.** "SEO" is the word site owners look for, and the industry treats AEO, GEO and LLMO as parts of SEO (Yoast, Rank Math and AIOSEO kept their names while adding llms.txt and AI features). The feature description already covers AI agents. |
| `AdvancedOptimization` | Too vague: reads like performance or database optimization, and nobody searches the module gallery for it. |
| A new display name only, such as "Search & AI Visibility", id unchanged | Acceptable if you want the broader name. Costs only menu, manifest, docs and screenshots. Keep the id. |
| A new module id (`CrestApps.OrchardCore.SearchVisibility` …) | Not worth it: the id is stored in every tenant's enabled features, in recipes, in permission names held by roles, in NuGet package ids that sites reference, and in 184 references across 11 areas of this repo (Products, Reviews, Learning, NLWeb, tests, docs, targets). It needs a migration that disables the old feature and enables the new one per tenant and a package rename with a forwarding package. |

The settings menu label "Advanced SEO" stays; the new tabs make the breadth visible.

---

## 10. Projects and building blocks

| Concept | Owner | How this plan uses it |
| --- | --- | --- |
| Contracts: `ILlmsTxtSectionProvider`, `IContentMarkdownRenderer`, `ILlmsTxtVisibility`, `ISeoCheck`, `SeoAuditContext`, results, lenses | `CrestApps.OrchardCore.Seo.Abstractions` | Other modules add sections and checks without a module reference |
| Audit engine, text statistics, readability, AI crawler catalog, llms.txt writer, catalogs and indexes | **new** `CrestApps.OrchardCore.Seo.Core` | Shared by the module, the agent tools, the Reports data set |
| HTML to Markdown | CrestApps.Core (decision 5) | Markdown pages, the audit, the agent, later the web crawler |
| robots.txt | Orchard Core SEO (`IRobotsProvider`) | AI crawler rules |
| Redirects | Orchard Core URL Rewriting | 404 monitor |
| Sitemaps | Orchard Core Sitemaps | T06, inclusion rule |
| Reports and charts | **Reports** | Data set, Overview charts |
| Notifications | Orchard Notifications | Score dropped, site issue |
| AI tools, profiles, prompts, metering, personas | **AI** | The agent |
| Background pacing, locks, telemetry, retention | `CrestApps.OrchardCore.Abstractions`, `YesSql.Core` | Audit task, IndexNow task, history pruning |
| Search and vector retrieval | OC Search, **AI Data Sources** | Internal link suggestions, near-duplicates |
| NLWeb, MCP, WebMCP | Our modules | llms.txt agent section, public WebMCP tools |

Check against `docs/engineering/reusability-audit-2026-11.md` before the first commit, and add a catalog row to `building-blocks.md` for "Page audits and SEO checks" and "llms.txt sections".

---

## 11. Phases (one PR, a commit per phase)

| Phase | Scope | Done when |
| --- | --- | --- |
| 0 | `Seo.Core` project; settings tabs (Structured data, llms.txt, AI crawlers, IndexNow, Audits); permissions; Content › SEO menu; deployment step for all settings | Existing settings page unchanged in behavior; recipes and deployment round-trip |
| 1 | AI crawler controls (section 4) | robots.txt shows the groups with OC's lines; static override still wins; preview matches output |
| 2 | llms.txt and llms-full.txt (section 3.1–3.4, 3.6–3.7) with caching, invalidation and preview | Spec-valid output; drafts, private and `noindex` items never listed; static file wins |
| 3 | Markdown pages (3.5): renderer chain, `.md` endpoint, `Accept` negotiation, `<link>`/`Link` headers | Blog, Agency and a Markdown-body site all produce clean Markdown |
| 4 | Structured data gaps (section 5) | Breadcrumbs and authors in the graph; Rich Results Test passes on the sample sites |
| 5 | Audit engine, checks, scoring, storage, background task (6.2–6.5) | Unit tests per check; a seeded site gets scores and site-level results |
| 6 | Search Optimization part, admin pages, editor panel, Reports data set, notifications, workflow event (6.6–6.8) | Pages through `<admin-list>`, editor panel on every type, data set in the Report Builder |
| 7 | SEO Expert agent (section 7) | Live-tested against a real model: suggestions shown, applied to drafts, never published |
| 8 | IndexNow, 404 monitor with URL Rewriting redirects, public WebMCP tools (8.1–8.3) | Requests visible in a test endpoint; redirects created as URL Rewriting rules |
| 9 | Docs (module page, user manual pages for each tab and for the agent, changelog), recipe schemas, sample recipe | Docs build passes |

Tests: unit tests for the llms.txt writer, visibility rule, robots groups, Markdown conversion, text statistics, each check and the scoring; integration tests for `/llms.txt`, `/llms-full.txt`, `.md`, `Accept`, robots.txt and `/{key}.txt` on a fresh tenant; Playwright for the settings tabs, the Pages list in both layouts, the page report and the editor panel. A full UI pass before handoff, then one full test run at the end.

---

## 12. Open decisions for you

1. **Name.** Keep "Advanced SEO" and the id (recommended), or change only the display name to "Search & AI Visibility"?
2. **Menu.** SEO Overview and Pages under **Content › SEO** (recommended, next to the records editors work on), or under **Search**?
3. **Defaults.** llms.txt, Markdown pages and IndexNow off until turned on (recommended), or llms.txt on for new sites?
4. **AI crawler defaults.** Opt-in with no rules (recommended), or "allow AI search, block training" preselected for new sites?
5. **HTML to Markdown.** Add `IHtmlToMarkdownConverter` to CrestApps.Core first (recommended), or start in `Seo.Core` and move it later?
6. **Upstream.** Comment on #20476 offering the structured section provider design, and step aside if Orchard Core ships llms.txt?
7. **AI checks in scores.** Shown separately by default (recommended), or counted in the lens scores?
8. **Agent name.** "SEO Expert agent" is what you meant by "SEO Export agent"?

---

## 13. What was built (2026-12-17)

The section 12 recommendations were accepted: the name and id stay, the pages are under **Content › SEO**, llms.txt, Markdown pages and IndexNow are off by default, AI crawler rules are opt-in, the converter went into CrestApps.Core first, and the agent is the SEO Expert.

Built on branch `ma/advanced-seo-ai-visibility`:

- **CrestApps.Core:** `IHtmlToMarkdownConverter` in `CrestApps.Core.DataIngestion` (branch `ma/html-to-markdown-converter` of CrestApps.Core, not pushed). OC builds against a local package until Core publishes a preview.
- **Phases 0–4:** permissions, the Content › SEO menu, settings tabs with recipe schemas and deployment steps; AI crawler rules; llms.txt and llms-full.txt with caching and preview; Markdown pages with `Accept` negotiation and alternate links; breadcrumbs.
- **Phases 5–6:** the audit engine (39 checks, scoring, `SeoPageAudit` documents with two indexes, history, background task), the Search Optimization part, the Overview, Pages and Report admin pages, and the score panel in the editor.
- **Phase 7:** seven tools, the **SEO Expert** profile template, and the same tools on `seo-agent`.
- **Phase 8:** IndexNow.

How the build differs from the plan:

- **No `Seo.Core` project.** The services stay internal to the module; the contracts other modules need (`ISeoCheck`, `SeoScoring`, `TextStatistics`, `ISeoContentVisibility`, `ILlmsTxtSectionProvider`, `IContentMarkdownProvider`) are in `Seo.Abstractions`. Add `Seo.Core` when a second module needs a service.
- **The agent extends `seo-agent`** instead of adding a second agent, and the profile template is a chat profile.
- **History is kept in the audit document** (90 daily points), not in a table of its own.
- **Audits are queued by marking the page** (`NeedsAudit`): publishing and **Audit all pages** mark pages, and the background task audits them.
- **IndexNow sends after each request** from a deferred task, one batch per request, instead of a background queue. A failed request is logged, not retried later.
- **AI-assessed checks were not built.** Every check is deterministic, so decision 7 has nothing to apply to yet.

Follow-ups, not in this branch:

1. **"Improve with AI" and suggestion cards (7.2, 7.3, 7.5).** The admin AI chat cannot start a session with a prompt or a content item, so the button needs that in the AI Chat module first. The one-shot review prompt, stored suggestions and batch reviews come with it.
2. **404 monitor with URL Rewriting redirects (8.2).** It extends the URL Rewriting integration and needs its own review.
3. **Public WebMCP tools (8.3).** It changes the WebMCP module.
4. **Reports data set, notifications and the workflow event (6.8).**
5. **`suggestInternalLinks` and `suggestImageAltText` tools.** The agent suggests links from `findSeoPages` and the content search for now.
6. **Upstream comment on #20476 (decision 6).** It is a public post, so it waits for your go-ahead.
7. **Release the CrestApps.Core change** and update `CrestAppsCoreVersion`.
