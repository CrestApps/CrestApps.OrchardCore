---
sidebar_label: NLWeb
title: "NLWeb: Let People and AI Agents Ask Your Site Questions"
description: Answer questions about your site asked in plain language by people, apps and AI agents, with the NLWeb standard.
technical_manual:
  - modules/nlweb
---

**NLWeb** lets people, apps and AI agents ask your site questions in plain language, such as "vegetarian recipes with cinnamon" or "which plans include phone support?". The site answers with the content items that match, each described with the same structured data its page publishes, and, when AI is on, a short summary or an answer written from them. NLWeb is an open standard, so AI assistants and search tools that support it can use your site without any custom work.

| | |
| --- | --- |
| **Menu** | **Settings** → **Search** → **NLWeb** |
| **Permission** | Ask the site questions with NLWeb (everyone has it at first); Manage the NLWeb settings (to change the settings) |
| **Feature** | NLWeb (it turns on Advanced SEO too) |

<AskYourAdmin />

This video shows the settings, the AI options, the tool for AI assistants, who can ask, and a deployment plan.

<YouTube video="nlweb" title="Video of NLWeb: choosing what it answers from, AI, the ask tool, who can ask and a deployment plan" />

## Before you start

NLWeb finds content with the site's search, so the site needs at least one of these:

- The **Search** feature, a search provider such as **Lucene** or **Elasticsearch**, and a search index of your content. The settings page warns you when no search provider is on.
- When AI is on, an **AI data source** of your content, which finds content by meaning rather than by words.

## Choose what NLWeb answers from
This part of the video chooses the indexes and content types and saves the Search and Protocol cards.

<YouTube video="nlweb" title="Video of choosing what NLWeb answers from: the indexes, content types, number of results, default mode and the Protocol card" start={98} end={174} />


1. Open **Settings** → **Search** → **NLWeb**. The page starts with the address the site answers questions at, and is four cards: **Search**, **Protocol**, **Data source** and **Artificial intelligence** (the last two show when AI is on).
2. In the **Search** card, tick the **Search indexes** to answer from. Each one reads as its name and its provider, such as `content (Lucene)`. The first one you tick is used unless a question names another one.
3. Optionally, tick the **Content types** answers can include. Leave them all unticked to include every content type.
4. Set the other fields.
5. Click **Save**.

| Field | What it does |
| --- | --- |
| **Search indexes** | The indexes questions are answered from. |
| **Content types** | The content types answers can include. Answers only ever include published content items the person asking may see. |
| **Number of results** | The most results an answer has, from 1 to 50. 10 at first. |
| **Default mode** | What a question gets when it does not ask for something else: **List** (the results only), **Summarize** (the results and a summary of them) or **Generate** (an answer written from the results). Summaries and answers need AI. |
| **Allow calls from other sites** | When on, pages and assistants on other sites can ask questions from the browser. They always get the answers a visitor who is not signed in would get. On at first. |
| **Accept the original protocol** | When on, the site also answers apps that use the first version of NLWeb. On at first. |

## Use AI to improve the answers
This part of the video goes through the Artificial Intelligence card and the Data Source card.

<YouTube video="nlweb" title="Video of the AI options: follow-up questions, ranking, summaries, answers and the AI data source" start={174} end={239} />


When AI is on, the settings page has an **Artificial intelligence** card. Each question then costs one or more calls to the AI model.

| Field | What it does |
| --- | --- |
| **AI deployment** | The AI model used. **Default utility deployment** uses the site's default small model. |
| **Understand follow-up questions** | When on, a follow-up such as "with cinnamon?", asked after "vegetarian muffins", is understood as "vegetarian muffins with cinnamon". On at first. |
| **Rank the results** | When on, the AI orders the results by how well they answer the question and drops the ones that do not. Off at first. |
| **Allow summaries** | When on, a question can ask for a summary of the results. On at first. |
| **Allow answers** | When on, a question can ask for an answer written only from the results, with links to them. On at first. |
| **AI data source** | In its own **Data source** card, shown when AI data sources are on. A data source of your content that is also searched by meaning. The results of the search indexes and of the data source are merged. **None** (the first choice) searches the indexes only. |

## Let AI assistants ask through MCP
This part of the video exposes the tool, offers it to a profile and asks the chat a question.

<YouTube video="nlweb" title="Video of the Ask the Site (NLWeb) tool: the MCP server, an AI profile and the chat" start={239} end={300} />


The **Ask the site (NLWeb)** tool exists while the **Orchard Core AI Agent** feature is on. It is in the **Content Management** group of the tool lists.

AI assistants that connect to the site with MCP can use NLWeb through it: open **Settings** → **Artificial intelligence**, find the **Exposed tools** card, and tick **Ask the site (NLWeb)** (leave **Expose all tools except destructive and security ones** unticked to choose tools one by one). You can also offer it to the site's own AI chat: edit an AI profile, open the **Capabilities** tab, and tick it under **Tools**. The tool answers as the person or app that uses it, so it only finds content that person may see.

## Who can ask
This part of the video shows the two permissions and turns on Rate Limits.

<YouTube video="nlweb" title="Video of who can ask: the roles, the two NLWeb permissions and the Rate Limits feature" start={300} end={346} />


Everyone can ask questions at first, including visitors who are not signed in, because the answers only hold content they could already see on the site. To limit NLWeb to some people, remove the **Ask the site questions with NLWeb** permission from the **Anonymous** and **Authenticated** roles in **Access control** → **Roles**, and give it to the roles that may ask. **Manage the NLWeb settings**, in the same list, decides who can open the NLWeb settings page.

On a public site, also turn on the **Rate limits** feature (**Tools** → **Features**): it limits how often each visitor can ask.

## Move the settings to another site
This part of the video adds the NLWeb settings step to a deployment plan.

<YouTube video="nlweb" title="Video of moving the NLWeb settings with a deployment plan" start={346} end={378} />


To copy these settings to another site, open **Tools** → **Deployments** → **Plans**, open a plan or add one, click **Add step**, and choose **NLWeb settings**. The step carries what NLWeb searches and returns, with the AI choices. Run the plan, and import its file on the other site.

## Tips

- What NLWeb returns about each content item is its structured data. To improve the answers, add the Schema.org part to your content types and describe them well; see [Advanced SEO](advanced-seo.md).
- When the search indexes change, for example when you add a content type to an index, rebuild the index so NLWeb finds the new content.
