---
sidebar_label: Advanced SEO
title: "Advanced SEO: Describe Your Site to Search Engines and AI"
description: Describe the site and its pages with schema.org structured data, so search engines show rich results and AI agents understand your content.
technical_manual:
  - modules/advanced-seo
---

Structured data describes the site and each page in a standard vocabulary, [schema.org](https://schema.org), that search engines and AI agents read. A product page can say its price and whether it is in stock. An event can say when and where it takes place. Search engines use this for rich results, such as prices, dates and star ratings in search results, and AI agents use it to answer questions about your content.

| | |
| --- | --- |
| **Menu** | **Settings** → **Search** → **Search engine optimization** → **Advanced SEO**; **Design** → **Content Definition** → **Content Types** (each content type) |
| **Permission** | Manage the advanced SEO settings (for the site settings); Edit content types (to add and set up the Schema.org part) |
| **Feature** | Advanced SEO |

<AskYourAdmin />

Once the feature is on, every page describes the site and who publishes it. To describe a content type's items, such as blog posts or events, add the **Schema.org** part to the content type and choose what they are. Products describe themselves, with their price and stock, without the part.

The first video covers the whole feature: the site, the publisher, a content type and an item's details. The second shows how an AI assistant sets it up, how it works with the **SEO** part, who may change it, and how to move the settings to another site.

<YouTube video="advanced-seo" title="Video of Advanced SEO: describing the site and its publisher, a content type with the Schema.org part, and an item's details" />

<YouTube video="advanced-seo-assistant-and-administration" title="Video of Advanced SEO with an AI assistant: the tools, asking the assistant, the SEO part, the permission and a deployment plan" />

## Describe who publishes the site

The video shows the settings page, field by field, and fills in a publisher.

<YouTube video="advanced-seo" title="Video of the Advanced SEO settings page: the two cards, the publisher, its logo and its profiles" start={103} end={165} />

1. Open **Settings** → **Search** → **Search engine optimization** → **Advanced SEO**.
2. Fill in the fields. The page has two cards: **Structured data**, with the three switches, and **Publisher**.
3. Click **Save**.

| Field | What it does |
| --- | --- |
| **Add structured data to pages** | When on, every public page describes the site and the content item it shows. On at first. |
| **Describe the web site** | When on, each page names the web site it belongs to and its publisher. On at first. |
| **Describe the site search** | When on, search engines are told how to search the site, so they can show a search box for it. This needs the site's search to be on. On at first. |
| **Publisher** | Who publishes the site: an **Organization**, such as a company, or a **Person**. Choose **None** to leave it out. |
| **Publisher name** | The name of the organization or person. Leave it empty to use the site name. |
| **Logo URL** | The organization's logo, or the person's photo. A URL that starts with a slash is on this site. |
| **Profiles on other sites** | One web address per line, such as the publisher's social network pages. |

## Describe a content type

The video adds the **Schema.org** part to an **Event** content type and walks through its property cards.

<YouTube video="advanced-seo" title="Video of describing a content type: the Schema.org part, its type, and a card for each property" start={165} end={287} />

1. Open **Design** → **Content Definition** → **Content Types** and click **Edit** next to the content type, such as **Blog Post**.
2. Click **Add Parts**, check **Schema.org** and click **Save**.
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

<YouTube video="advanced-seo" title="Video of an item's Schema.org tab: the boxes editors fill in, and the preview of what the page publishes" start={287} end={340} />

When a property is set to **Editors enter it on each item**, the item's editor has a **Schema.org** tab with a box for it, such as **Start date** for an event or **Event status**. The tab also has:

- **Publish no structured data about this item**: leaves this item out of its page's structured data.
- **Preview of the JSON-LD**: what the item's page publishes, as it was last saved. It appears once the item has been saved.

When the content type leaves nothing to editors, the tab shows a note instead of boxes, saying to choose **Editors enter it on each item** for a property in the part's settings.

## Set it up with the AI assistant

When AI is on, the AI assistant can do this for you, if its profile has the **Search engine optimization** tools. They need the **AI Services** and **Orchard Core AI Agent** features. On the profile's **Capabilities** tab, under **Tools**, the **Search engine optimization** group lists **Get Schema.org options**, **Configure content type Schema.org**, **Configure site structured data** and **Get content item structured data** (the group also has **Get Robots.txt**). The **SEO agent**, under **Agents**, carries all of them: ticking it clears the ticks of the tools it carries and hides them from the list. Ask, for example:

- *"Describe blog posts as schema.org BlogPosting, with the image and tags."*
- *"Set up the Event content type for schema.org events; editors should enter the event status."*
- *"Our site is published by the organization Contoso, with the logo /media/logo.png and our LinkedIn page."*

It chooses the type, maps the properties to the content type's fields, and tells you what it set up and which required properties are still missing. The person chatting needs **View content types** to see the options, **Edit content types** to set up a content type, and **Manage the advanced SEO settings** for the site's publisher and profiles. To check its work, open the content type's **Schema.org** part: the type and the property cards are filled in.

The video ticks the tools on a profile, asks for an **Article** and opens the result.

<YouTube video="advanced-seo-assistant-and-administration" title="Video of giving an assistant the Search Engine Optimization tools" start={86} end={152} />

<YouTube video="advanced-seo-assistant-and-administration" title="Video of asking the assistant to set up a content type, and checking what it saved" start={152} end={199} />

## The SEO part

<YouTube video="advanced-seo-assistant-and-administration" title="Video of the SEO tab: the meta description, the social image and the Google Schema box" start={199} end={230} />

When the content item has Orchard Core's **SEO** part, its **Meta Description** and **Default social image** are used for the description and the image. JSON-LD that an editor types in the SEO part's **Google Schema** box (shown when the content type's SEO part settings turn it on) is merged into the page's structured data, so the page still has a single description of itself.

## Who can change it

**Manage the advanced SEO settings** lets a role open the **Advanced SEO** settings page. The **Schema.org** part's settings belong to the content type, so changing them on the page needs **Edit content types**, like any other change to a content type. The assistant's tools need the same permissions.

<YouTube video="advanced-seo-assistant-and-administration" title="Video of giving a role the permission to manage the advanced SEO settings" start={230} end={255} />

## Move the settings to another site

In a deployment plan, add the **Structured data settings** step: it carries whether structured data is added to pages, and the publisher with its logo and profiles. What you chose for each content type travels with the content type, so add the **Update Content Definitions** step too and pick the content types.

<YouTube video="advanced-seo-assistant-and-administration" title="Video of a deployment plan with the Structured data settings and Update Content Definitions steps" start={255} end={283} />

## Pages that are not content items

Pages built by a developer, such as a hard-coded About or Contact page, can describe themselves in code, in their view or in their Liquid template. Ask your developer; the details are in the technical manual.

## Check a page

<YouTube video="advanced-seo-assistant-and-administration" title="Video of checking a page with a validator" start={283} end={314} />

Open a page of the site and use a validator such as Google's **Rich Results Test** or the **Schema Markup Validator** at validator.schema.org with the page's address. Both show what the page says about itself, and warn about missing details.
