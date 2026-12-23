---
sidebar_label: Advanced SEO
title: Advanced SEO
description: "Describe your site with schema.org data, score pages for search and AI answers, improve them with the SEO Expert and reach AI agents."
technical_manual:
  - modules/advanced-seo
---

Advanced SEO helps search engines and AI assistants find your site, understand it and cite it. With it you can:

- [say who publishes the site](#describe-who-publishes-the-site) and [describe your content](#describe-a-content-type), so results can show prices, dates and ratings,
- [score your pages](#score-your-pages) and [fix what the scores find](#improve-pages-with-the-seo-expert),
- [offer the site to AI agents](#offer-the-site-to-ai-agents) and [choose which AI crawlers may read it](#choose-which-ai-crawlers-may-read-the-site),
- [tell search engines about changes](#tell-search-engines-about-changes).

<YouTube video="seo-ai-visibility" title="Video of SEO and AI visibility: what the five terms mean, turning on Advanced SEO and a tour of what it does" />

| | |
| --- | --- |
| **Menu** | **Settings** → **Search** → **Search engine optimization** → **Advanced SEO**; **Content** → **SEO**; **Design** → **Content definition** → **Content types** (each content type) |
| **Permission** | Manage the advanced SEO settings (for the site settings); View the SEO scores and reports of pages and Audit pages for SEO on demand (for **Content** → **SEO**); Edit content types (to add and set up the Schema.org part) |
| **Feature** | Advanced SEO |

<AskYourAdmin />

Once the feature is on, every page describes the site and who publishes it. To describe a content type's items, such as blog posts or events, add the **Schema.org** part to the content type and choose what they are. Products describe themselves, with their price and stock, without the part.

The first video covers the whole feature: the site, the publisher, a content type and an item's details. The second shows how an AI assistant sets it up, how it works with the **SEO** part, who may change it, and how to move the settings to another site.

<YouTube video="advanced-seo" title="Video of Advanced SEO: describing the site, its breadcrumbs and its publisher, a content type with the Schema.org part, and an item's details" />

<YouTube video="advanced-seo-assistant-and-administration" title="Video of Advanced SEO with an AI assistant: the tools, asking the assistant, the SEO part, the permission and a deployment plan" />

## The terms used here

Structured data describes the site and each page in a standard vocabulary, [schema.org](https://schema.org), that search engines and AI agents read. A product page can say its price and whether it is in stock. An event can say when and where it takes place. Search engines use this for rich results, such as prices, dates and star ratings in search results, and AI agents use it to answer questions about your content.

People find a site in more ways than a list of search results, and five short names describe them. **SEO** (search engine optimization) is helping search engines find, understand and rank your pages. **AEO** (answer engine optimization) is being the direct answer: the box above the results, or what a voice assistant reads out. **GEO** (generative engine optimization) is being cited when an AI writes an answer, as in ChatGPT search or Perplexity. **AIO** is appearing in the AI summaries that search engines show above their results, such as Google's AI Overviews. **LLMO** (large language model optimization) is making sure AI models understand your site and describe it correctly, from facts they can read and trust. Advanced SEO scores every page for all five, and offers the site to AI agents.

## Describe who publishes the site

The video shows the settings page, field by field, and fills in a publisher.

<YouTube video="advanced-seo" title="Video of the Advanced SEO settings page: the Structured data tab, its Pages and Publisher cards, breadcrumbs, the publisher, its logo and its profiles" start={102} end={186} />

1. Open **Settings** → **Search** → **Search engine optimization** → **Advanced SEO**.
2. Fill in the fields. The page has tabs: **Structured data**, **llms.txt**, **Audits** and **IndexNow**. The AI crawler rules are on Orchard Core's **Robots** page, described below. The first tab has two cards: **Pages**, with the four switches, and **Publisher**. The other tabs are described below.
3. Click **Save**.

| Field | What it does |
| --- | --- |
| **Add structured data to pages** | When on, every public page describes the site and the content item it shows. On at first. |
| **Describe the web site** | When on, each page names the web site it belongs to and its publisher. On at first. |
| **Describe the site search** | When on, search engines are told how to search the site, so they can show a search box for it. This needs the site's search to be on. On at first. |
| **Describe breadcrumbs** | When on, each page tells search engines where it sits in the site, from its address: the home page, then each page whose address the page's address starts with, such as `/guides` for `/guides/composting-at-home`. Search engines may show that trail instead of the address. This needs the page's content type to have an address (the **Autoroute** part). On at first. |
| **Publisher** | Who publishes the site: an **Organization**, such as a company, or a **Person**. Choose **None** to leave it out. |
| **Publisher name** | The name of the organization or person. Leave it empty to use the site name. |
| **Logo URL** | The organization's logo, or the person's photo. A URL that starts with a slash is on this site. |
| **Profiles on other sites** | One web address per line, such as the publisher's social network pages. |

## Describe a content type

The video adds the **Schema.org** part to an **Event** content type and walks through its property cards.

<YouTube video="advanced-seo" title="Video of describing a content type: the Schema.org part, its type, and a card for each property" start={186} end={309} />

1. Open **Design** → **Content definition** → **Content types** and click **Edit** next to the content type, such as **Blog Post**.
2. Click **Add parts**, check **Schema.org** and click **Save**.
3. Next to the **Schema.org** part, click **Edit**.
4. In **Schema.org type**, choose what the items are, such as **BlogPosting**, **Event**, **Recipe** or **LocalBusiness**. The types are grouped, and each has a link to its description on schema.org and to Google's guide. To use any other schema.org type, choose **Another schema.org type…** and type its name.
5. The **Properties** list fills in with the properties the type needs, each taking its value from the most likely place. Each property is a card, like the items of a bag: its header shows the property with its schema.org name, whether it is required or recommended, and where its value comes from (for example, *Headline headline ← Title*). Click a card to open it and change:
   - **Property**: the schema.org property. Properties marked **Required** or **Recommended** are the ones Google looks for.
   - **Value from**: where the value comes from. Choose one of the content type's fields, a value every item has (title, summary, body, page URL, author, dates, language, the site's publisher or name), or, under **Other**:
     - **A fixed value**, the same for every item;
     - **Editors enter it on each item**, which adds a box to the item's **Schema.org** tab;
     - **Liquid template**, for a value built from several fields.
   - **Value**: for **A fixed value**, the value itself (a list when the property has a few allowed values, such as **Event status**); for **Liquid template**, the template; for the other sources, a note about where the value comes from.
   - A ★ marks the source the editor suggests for the property.
6. Use **Add property** to pick another property from the list, grouped by required, recommended and other (**Another property…** at the end is for a name that is not listed), and **Add suggested properties (n)** to add the suggested ones still missing; *n* is how many are missing, and the button is disabled when none is. Reorder cards with the arrows, and remove one with its trash button.
7. A warning lists the required properties no card gives yet. Open **Preview** to see the shape of what each page will publish.
8. Click **Save**.

You don't need rows for the name, page address, description, dates and language: every item gets them. Add them only to take them from somewhere else, such as a **Teaser** field for the description.

## Fill in an item's details

The video fills in an event's end date, status and location, and shows what the page publishes.

<YouTube video="advanced-seo" title="Video of an item's Schema.org tab: the boxes editors fill in, and the preview of what the page publishes" start={309} end={371} />

When a property is set to **Editors enter it on each item**, the item's editor has a **Schema.org** tab with a box for it, such as **Start date** for an event or **Event status**. The tab also has:

- **Publish no structured data about this item**: leaves this item out of its page's structured data.
- **Preview of the JSON-LD**: what the item's page publishes, as it was last saved. It appears once the item has been saved.

When the content type leaves nothing to editors, the tab shows a note instead of boxes, saying to choose **Editors enter it on each item** for a property in the part's settings.

## Set it up with the AI assistant

When AI is on, the AI assistant can do this for you, if its profile has the **Search engine optimization** tools. They need the **AI Services** and **Orchard Core AI Agent** features. On the profile's **Capabilities** tab, under **Tools**, the **Search engine optimization** group lists four tools for structured data: **Get Schema.org options**, **Configure content type Schema.org**, **Configure site structured data** and **Get content item structured data**. The group also has **Get Robots.txt** and the tools of the [SEO Expert](#improve-pages-with-the-seo-expert); tick only the four for this job. The **SEO agent**, under **Agents**, carries all of them: ticking it clears the ticks of the tools it carries and hides them from the list. Ask, for example:

- *"Describe blog posts as schema.org BlogPosting, with the image and tags."*
- *"Set up the Event content type for schema.org events; editors should enter the event status."*
- *"Our site is published by the organization Contoso, with the logo /media/logo.png and our LinkedIn page."*

It chooses the type, maps the properties to the content type's fields, and tells you what it set up and which required properties are still missing. The person chatting needs **View content types** to see the options, **Edit content types** to set up a content type, and **Manage the advanced SEO settings** for the site's publisher and profiles. To check its work, open the content type's **Schema.org** part: the type and the property cards are filled in.

The video ticks the tools on a profile, asks for an **Article** and opens the result.

<YouTube video="advanced-seo-assistant-and-administration" title="Video of giving an assistant the Search engine optimization tools" start={88} end={162} />

<YouTube video="advanced-seo-assistant-and-administration" title="Video of asking the assistant to set up a content type, and checking what it saved" start={162} end={209} />

## The SEO part

<YouTube video="advanced-seo-assistant-and-administration" title="Video of the SEO tab: the score, the meta description, the social image and the Google schema box" start={209} end={246} />

When the content item has Orchard Core's **SEO** part, its **Meta description** and **Default social image** are used for the description and the image. JSON-LD that an editor types in the SEO part's **Google schema** box (shown when the content type's SEO part settings turn it on) is merged into the page's structured data, so the page still has a single description of itself.

## Who can change it

**Manage the advanced SEO settings** lets a role open the **Advanced SEO** settings page. The **Schema.org** part's settings belong to the content type, so changing them on the page needs **Edit content types**, like any other change to a content type. The assistant's structured data tools need the same permissions. The SEO Expert's tools need **View the SEO scores and reports of pages**, and the right to edit an item before they save a draft of it.

<YouTube video="advanced-seo-assistant-and-administration" title="Video of giving a role the permission to manage the advanced SEO settings" start={246} end={273} />

## Move the settings to another site

In a deployment plan, add the **Structured data settings** step: it carries whether structured data is added to pages, and the publisher with its logo and profiles. The **llms.txt settings**, **AI crawler settings**, **SEO audit settings** and **IndexNow settings** steps carry the other tabs. What you chose for each content type travels with the content type, so add the **Update content definitions** step too and pick the content types.

<YouTube video="advanced-seo-assistant-and-administration" title="Video of a deployment plan with the Structured data settings and Update content definitions steps, and the other Advanced SEO steps" start={273} end={323} />

## Score your pages

**Content** → **SEO** scores every published page from 0 to 100, with a grade from A to F, for five goals:

- **SEO**: ranking in search results.
- **AEO** (answer engines): being the direct answer, such as a featured snippet or a voice answer.
- **GEO** (generative engines): being cited in AI answers, such as ChatGPT search or Perplexity.
- **AIO** (AI Overviews): appearing in the AI summaries of search engines.
- **LLMO** (language models): being understood and described correctly by AI models.

The scores come from about forty checks based on published guidelines, such as Google's search documentation and Lighthouse. They show what to improve. They are not a search engine's ranking, which no tool can know.

A grade is A from 90, B from 75, C from 60, D from 40 and F below. A failed critical check, such as a page that asks search engines not to index it, holds every score it counts toward at 40 at most.

- **Overview** shows the average of each score, how many pages have each grade, and the problems found on the most pages. Click a grade to list its pages, or a problem to list the pages that have it. **Audit all pages** checks every page again in the background.
- **Pages** lists the pages with their grade and scores, the lowest score first. Search by title, or filter by content type or grade. To list the pages with one problem, click it under **Top issues** on the overview; a banner names the problem, and **Show all pages** clears it.
- Open a page to see its **report**: every check, what it found, how to fix it and where the rule comes from. Once the page has been audited on two different days, the report ends with its score history, one line a day. **Audit now** checks it again. **View as Markdown** opens what AI agents read when Markdown pages are on.

<YouTube video="seo-page-scores" title="Video of the SEO overview, the list of pages and a page's report" start={113} end={278} />

A page is checked a few minutes after you publish it, when **Audit pages after they are published** is on in the settings (it is by default) and the site's **Base URL** is set in **Settings** → **General**. The audit opens the page like a visitor, so without a base URL it cannot, and the report says so. **Audit now** works without it. The **SEO** tab of the content editor shows the page's latest scores, with a link to the report. To raise a score, follow the report's advice, publish the change and click **Audit now**: the report shows the new scores at once.

<YouTube video="seo-page-scores" title="Video of the scores in the content editor and of raising a page's score" start={278} end={372} />

To tell the audit what a page is about, add the **Search Optimization** part to the content type. The video shows it from adding the part to the permissions.

<YouTube video="seo-search-optimization-and-audits" title="Video of Search Optimization and SEO audits: the part, the checks, breadcrumbs, the Audits settings, the background task and the permissions" />

1. Open **Design** → **Content definition** → **Content types**, click **Edit** next to the type, click **Add parts**, tick **Search Optimization** and click **Add selected parts**. Add it to each type whose pages you want to target. A page without it is still audited: its report says it has no focus keyphrase.
2. Edit a page of that type and open its **SEO** tab. The **Search Optimization** fields come after the score panel and Orchard Core's SEO fields:

| Field | What it does |
| --- | --- |
| **Focus keyphrase** | The phrase people search for that the page should be found for. The audit looks for it in the title, the meta description, the first paragraph, the headings and the address, and checks that it is not used too often. |
| **Related keyphrases** | Other phrases, synonyms or variants, one per line. They are kept with the page; the audit checks only the focus keyphrase. |
| **Questions this page answers** | One question per line, as people ask them. The audit looks for a subheading that asks each, because answer engines quote a short answer under a heading that asks the question. |
| **Cornerstone page** | One of your main pages on its topic. The audit expects more words of it: **Fewest words of a cornerstone page**, 900 unless you change it. |
| **Do not offer this page to AI agents** | Keeps the page out of `llms.txt`, serves no Markdown version of it and does not send it to IndexNow. |
| **Do not audit this page** | Takes the page out of the audits and the scores. The audit it already has goes as soon as you publish the page. **Audit now** still audits it. |

<YouTube video="seo-search-optimization-and-audits" title="Video of adding the Search Optimization part to a content type and filling it in" start={80} end={185} />

3. Click **Publish**. Open the page's report from **Content** → **SEO** → **Pages** and click **Audit now**: the checks that use the new fields now say where the keyphrase is missing, which question has no heading and how many words a cornerstone page needs.

<YouTube video="seo-search-optimization-and-audits" title="Video of how the report's checks change once the page has a keyphrase, questions and a cornerstone mark" start={185} end={235} />

The report's **Structured data** group includes **The page has breadcrumbs**. It passes when the page describes where it sits in the site, which **Describe breadcrumbs** on the Structured data tab of the settings turns on or off.

<YouTube video="seo-search-optimization-and-audits" title="Video of the breadcrumbs check and the Describe breadcrumbs setting" start={235} end={261} />

The settings' **Audits** tab has two cards. The audit opens each page by its address, so set the **Base URL** in **Settings** → **General** first.

- **When pages are audited**: **Audit pages after they are published** (a page is audited in the background a few minutes after publishing), **Audit again after (days)** (7 at first), **Pages per run** (20) and **Content types**. Leave **Content types** empty to audit every type whose items have pages of their own. Pick only the types you want scored: each audit opens the page like a visitor does.
- **Checks**: **Checks that run** lists every check; untick one to leave it out of the scores (saved audits remember which checks they ran). **Fewest words of a page** (300), **Fewest words of a cornerstone page** (900), **Most words without a subheading** (300) and **Lowest reading ease** (60) are the limits the content checks use.

A background task named **SEO page audits** (**Tools** → **Background tasks**) runs every five minutes. It audits pages that were never audited and pages whose last audit is older than **Audit again after (days)**, at most **Pages per run** each time. **Run now**, in the task's **Actions** menu, starts it at once. No setting turns the audits off: disable the task to stop them.

<YouTube video="seo-search-optimization-and-audits" title="Video of the Audits settings tab and the SEO page audits background task" start={261} end={347} />

**View the SEO scores and reports of pages** lets a role see these pages and the score panel; **Audit pages for SEO on demand** lets it start **Audit now** and **Audit all pages**. The **Editor** role has both at first. **Manage the advanced SEO settings** opens the settings and includes both.

<YouTube video="seo-search-optimization-and-audits" title="Video of the permissions that show the scores and start audits" start={347} end={381} />

## Improve pages with the SEO Expert

The SEO Expert is an AI assistant that knows your scores. The video creates it, asks it which pages to fix, and publishes the draft it saves.

<YouTube video="seo-expert" title="Video of creating the SEO Expert, asking it which pages to fix and publishing the draft it saves" />

Create it from a profile template: **Artificial intelligence** → **Profiles** → **Add profile**, type SEO in the filter of the **New AI profile** window, and click **Start** on the **SEO Expert** card. Give the profile a technical name (it cannot be changed later) and click **Create profile**. The instructions are written for you. The template needs the **Orchard Core AI Agent**, **AI Chat** and **Advanced SEO** features, and the pages must be audited first: see [Score your pages](#score-your-pages).

<YouTube video="seo-expert" title="Video of the New AI profile window, the SEO Expert card and the profile's tools" start={84} end={204} />

On the profile's **Capabilities** tab, the **Search engine optimization** group has the tools it uses: some read the overview, the pages, a page's report and a page as Markdown, **Audit SEO page** scans a page now, four save drafts (**Update SEO metadata**, **Update search optimization**, **Propose content edit** and **Set content item Schema.org values**), and the rest change the **Audits**, **llms.txt** and **IndexNow** tabs and the AI crawler rules. The **SEO page agent** carries the page tools, so you can tick it on an assistant you already have instead.

To use it, open the profile's **Actions** menu and click **New chat**. Ask it, for example:

- *"Which pages score worst, and why?"*
- *"Review Garden notes for me. What should I fix first?"*
- *"Write a better title and meta description for the garden tools guide."*

### Scan a page and fix its findings

Open the page in the editor, open the chat and ask *"Do an SEO scan of this page."* The assistant knows which page you are on. You can also paste the page's address. It audits the page now, like **Audit now**, and answers with the scores and what it found. The page must be published.

Then ask *"Fix all findings."* The assistant:

- fixes what it can on its own, such as the title, the description, the focus keyphrase, a direct answer under a question heading, a subheading or the text of an image, and saves each change to a **draft**;
- asks you for the facts it must not invent, such as sources, figures or quotes;
- lists the changes that affect the whole site, such as letting AI crawlers in or turning on Markdown pages, and makes them only if you say yes;
- tells you what only a person can fix, such as a slow server or a missing social image.

Review the drafts it lists and publish them, then ask it to scan the page again.

You can also ask it to change the settings, for example *"Turn on llms.txt with a summary of the site"*, *"Block AI training crawlers but allow AI search"* or *"Audit every blog post again"*.

It reads the page and its report, explains the score in plain words and suggests the text. Its answers come from the AI model you chose, so they differ each time.

<YouTube video="seo-expert" title="Video of asking the SEO Expert which pages score worst and reviewing one page" start={204} end={258} />

When you agree, it saves the change as a **draft** and tells you where to open it in the editor: nothing changes on the site until you review and publish the draft. If it cannot place a passage in the body, ask again, or add the text yourself in the editor. It never invents statistics, quotes or sources, and never changes a page's address. After you publish, ask it to check the page again to see the new scores.

<YouTube video="seo-expert" title="Video of the SEO Expert saving a draft, reviewing it in the editor, publishing it and checking the scores again" start={258} end={346} />

### Who can use it

A role needs **Query AI profile** for the profile (or **Query any AI profile**) to chat with it. Each tool also checks the person chatting: the reading tools need **View the SEO scores and reports of pages**, scanning a page also needs **Audit pages for SEO on demand**, the draft tools save only to a page the person may edit, with **Edit content for others** or **Edit own content**, and the settings tools need **Manage the advanced SEO settings**. Sending pages to IndexNow asks for approval in the chat first. **Ask AI to review pages and suggest SEO improvements** gives no access on its own.

<YouTube video="seo-expert" title="Video of the permissions that decide who may use the SEO Expert" start={346} end={398} />

## Offer the site to AI agents

This video turns on llms.txt, llms-full.txt and the Markdown versions of pages, and shows what agents read.

<YouTube video="seo-llms-txt-and-markdown" title="Video of llms.txt, llms-full.txt and Markdown pages" />

The **llms.txt** tab, off until you turn it on, publishes:

- **/llms.txt**, an index of the site for AI assistants: its name, a summary, links you choose and the newest pages of the content types you pick.
- **/llms-full.txt**, the same with the full text of each page.
- **Markdown versions of pages**, at each page's address with `.md` added (the home page at `/index.md`), which AI agents read more easily than HTML.

Turn them on with four boxes:

- **Serve /llms.txt** publishes the index.
- **Serve /llms-full.txt** adds the file with the full text. It needs **Serve /llms.txt**.
- **Serve Markdown versions of pages** serves each public page as Markdown, and to requests that accept `text/markdown`. Search engines are asked not to index these copies.
- **Point pages to their Markdown version**, on by default, adds a link element and a `Link` header to each public page, so an agent that opens the page finds its Markdown version.

Under the boxes, choose what the index says and lists:

- **Title** is the heading of the file. Leave it empty to use the site name.
- **Summary** says in a sentence or two what the site is and who it is for. Agents read it first.
- **Details** is optional Markdown written after the summary. Headings in it start at level 3.
- **Key links heading** names the section of key links (**Key pages** when empty), and **Key links** lists the pages an agent should read first, one per line, as `[Title](/path)` or `[Title](/path): notes`. A path that starts with a slash is on this site.
- **Content types** adds a section for each type you pick, with its most recently changed public pages. Only content types whose items have pages of their own are listed.
- **Optional content types** are listed last, in a section named **Optional**, which agents may skip when they need a shorter read.

The **Limits** section caps the size: **Links per section** (how many pages each content type lists), **Pages in llms-full.txt**, **Size of llms-full.txt (KB)** (the file stops at whichever limit comes first) and **Cache time (minutes)**. The files are kept for the cache time, and publishing, unpublishing or removing a content item, or saving these settings, builds them again at once. A browser may keep a copy of a file for up to five minutes, so reload it to see a change.

Only published pages that anonymous visitors may view and that search engines may index are offered. A page is also left out when it is excluded from the sitemaps, or when its **Search Optimization** part has **Do not offer this page to AI agents** ticked: its Markdown address then finds nothing, and the page is not sent to IndexNow. The **Preview** section shows `/llms.txt` as it is built from the saved settings (and, before the file is turned on, what it would serve), with a link to open it.

## Choose which AI crawlers may read the site

<YouTube video="seo-ai-crawlers-and-indexnow" title="Video of the AI crawler rules on the Robots page: the policies, one crawler's own rule, an added crawler and the site's robots.txt" start={116} end={311} />

This video sets the AI crawler policies, gives one crawler its own rule, adds a crawler, and opens the site's `robots.txt`.

Advanced SEO adds rules to the site's `robots.txt` for the crawlers of AI companies. They sit on Orchard Core's own robots.txt page, below its **Rules** card, so everything about `robots.txt` is in one place. It needs Orchard Core's **SEO** feature, which serves `robots.txt`: turn it on first. Open **Settings** → **Search** → **Search engine optimization** → **Robots**. Advanced SEO adds two cards: **AI crawlers** with the policy of each kind of crawler, and **AI crawler list** for single ones. The cards need the permission to manage the Advanced SEO settings, which also opens the Robots page. Nothing is written until you choose a policy, and `robots.txt` is a request: well-behaved crawlers follow it, others may not.

**AI crawlers** has one list for each kind of crawler. Choose **No rule**, **Allow** or **Disallow**:

- **AI search**: crawlers that read pages to show and cite them in AI search answers. Blocking them keeps the site out of those answers.
- **Assistant fetch**: assistants that open a page because a person asked them to.
- **AI training**: crawlers that collect pages to train AI models. Blocking them does not remove the site from AI search: they are separate crawlers.
- **AI use tokens**: tokens such as `Google-Extended` and `Applebot-Extended`. They are not crawlers: disallowing them keeps pages out of those companies' AI models while their search crawlers still index the site.

Two more choices shape what is written:

- **Preset** sets the four policies when you save: **Allow AI search, block training**, **Allow all AI crawlers**, **Block all AI crawlers** or **Write no AI rules**. A preset also clears the policy of every single crawler. After the save the list reads **Keep the policies below** again, and the four lists show what the preset chose.
- **Write content signals** adds a `Content-Signal` line (`ai-input` and `ai-train`) that states the same choices. It is a newer, non-standard line that some crawlers and networks read. It goes in the group of all robots and in the group of each allowed AI crawler.

**AI crawler list** shows the AI crawlers the site knows, with their company, their kind and, under **Now**, the rule each follows today. A crawler follows the policy of its kind. To give one its own rule, choose **Allow** or **Disallow** in its **Policy** list instead of **Same as its kind**.

A crawler that is not in the list can be added with **Add crawler**: type its user agent (the name it gives in `robots.txt`, such as `ExampleBot`) and its company, and choose its kind. It then follows the policy of its kind, or one you choose for it. The red trash button removes a crawler you added. Its **Now** column fills in after you save.

Paths are set once, in Orchard Core's **Additional rules**. A crawler that is allowed gets a group of its own and then follows only that group, so Advanced SEO copies the admin path and the `Allow` and `Disallow` lines of the `User-agent: *` group into it. For example, `Disallow: /members` in **Additional rules** keeps allowed AI crawlers out of `/members` too. The one line it does not copy is `Disallow: /`: when you ask all robots to stay away and allow an AI crawler, that crawler may still read the site.

Orchard Core's **Preview** card, at the end of the page, shows the file as the site serves it now. It changes when you save, and seeing it needs the permission to manage the SEO settings. **Open robots.txt**, in the **AI crawlers** card, opens the real file in the browser. When **Additional rules** also has rules for an AI crawler you chose a policy for, the **AI crawlers** card names it: both sets of rules are written in the same group, so check the result.

## Tell search engines about changes

<YouTube video="seo-ai-crawlers-and-indexnow" title="Video of turning on IndexNow, opening its key file and what is sent" start={311} end={409} />

This video turns on IndexNow, opens the key file, and explains what is sent and when.

The **IndexNow** tab sends the address of each page that is published, unpublished or removed to the search engines that share IndexNow, such as Bing, Yandex, Naver and Seznam. They update their results sooner. Google does not take part and keeps using the sitemaps. Tick **Send changed pages to IndexNow**, leave **Key** empty and save: a key is made for you. The address is sent once the change is saved; saving a draft sends nothing.

- **Key** proves the site sent its own pages. It is public by design: the site serves it as a file, and the link under the box (`/<key>.txt`) opens it while IndexNow is on. Tick **Make a new key when saving** to replace it.
- **Send to** picks the one address the pages go to. Keep **All IndexNow engines**: each engine passes what it receives to the others, so one address reaches them all, and choosing more than one would only send each page twice.
- Pages hidden from search engines, and pages kept from AI agents with the **Search Optimization** part, are not sent when they are published.
- Search engines must be able to fetch the key file, so IndexNow works once the site has a public address in **Settings** → **General**. While the base URL is not a public address, the tab says so and nothing is sent.

Only the address is sent, never the page: the engines then visit it. The site keeps no list of what it sent, and the tab shows no status or history, so use a search engine's webmaster tools to see what it received.

## Pages that are not content items

Pages built by a developer, such as a hard-coded About or Contact page, can describe themselves in code, in their view or in their Liquid template. Ask your developer; the details are in the technical manual.

## Check a page

<YouTube video="advanced-seo-assistant-and-administration" title="Video of checking a page: the page's SEO report and the outside validators" start={323} end={358} />

Open the page's report under **Content** → **SEO** first: its structured data checks say whether the page describes itself, whether the structured data has the properties its type requires, and whether it matches the page. Then open a page of the site and use a validator such as Google's **Rich Results Test** or the **Schema Markup Validator** at validator.schema.org with the page's address. Both show what the page says about itself, and warn about missing details.
