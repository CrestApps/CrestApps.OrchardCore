---
sidebar_label: Overview
sidebar_position: 1
title: AI Data Sources
description: AI data source management, knowledge base indexing, and RAG search capabilities for Orchard Core.
user_manual:
  - user-manual/ai/knowledge
---

| | |
| --- | --- |
| **Feature Name** | AI Data Sources |
| **Feature ID** | `CrestApps.OrchardCore.AI.DataSources` |

Provides AI data source management, knowledge base indexing, and RAG search capabilities.

> This feature is enabled automatically when you enable one of the provider modules (Elasticsearch, Azure AI Search).

## Overview

This module provides AI data source management, knowledge base (KB) indexing, and Retrieval-Augmented Generation (RAG) search capabilities for Orchard Core. It enables any AI provider and orchestrator to leverage structured data sources for contextual AI responses.

- **Data Source Management** — Create and manage AI data sources that connect to Orchard-managed search index profiles or external provider-backed sources.
- **Knowledge Base Indexing** — Automatically chunks, embeds, and indexes source documents into a master AI Knowledge Base index for efficient vector search.
- **RAG Search Tool** — An AI tool (`DataSourceSearchTool`) that performs vector search against the KB index and injects relevant context into AI conversations.
- **Early (Preemptive) RAG** — Optionally pre-fetches relevant context before AI completion to reduce latency and improve response quality.
- **Real-Time Sync** — Automatically queues incremental KB updates when source content changes or when provider indexes are updated through Orchard Core indexing.
- **Background Sync** — CrestApps.OrchardCore defers incremental sync work until the current request completes, then hands it to an Orchard background job through the Orchard-specific indexing service adapter so the KB index stays aligned without blocking the UI. A nightly alignment task still repairs drift.
- **OData Filtering** — An AI profile, a chat interaction or a data source search tool instance can narrow retrieval with an OData filter, which is translated to the knowledge base provider's own query. See [Filtering retrieval](#filtering-retrieval).
- **Deployment & Recipe Support** — Export and import data source configurations via Orchard Core deployment plans and recipes.

## Getting Started

1. **Create a Knowledge Base Index** — In the admin menu go to **Search** → **Indexing**, click **Add Index**, then select one of:
   - **AI knowledge base index (Elasticsearch)**
   - **AI knowledge base index (Azure AI Search)**
2. **Add a Data Source** — Click **Add data source**, choose a source type from the modal, then configure the shared destination index and field mappings plus any source-specific connection settings.
3. **Automatic Indexing** — Documents from the source index are chunked, embedded, and stored in the KB index for efficient retrieval.
4. **AI Integration** — Attach data sources to AI profiles or chat interactions. The RAG tool searches the KB index and provides relevant context to the AI model.

### End-to-End Screencast

<YouTube video="ai-data-sources" title="Video overview of data sources in the admin" />

The video above shows an administrator indexing content, creating the knowledge base index and a data source, choosing it on a profile, and asking a question.

The User Manual page [Knowledge](../../user-manual/ai/knowledge.md) has a screencast of the full Elasticsearch-backed RAG flow: reviewing the **Articles** content index and the **AI RAG Knowledge Base** index, creating an **AI Data Source** that maps the Articles index to the knowledge base, syncing the embeddings, creating an AI profile that is **restricted to the indexed data**, and asking a question that is answered strictly from the indexed articles with the source article as a linked reference. The same page describes every field of the data source editor and of the profile's **Knowledge** tab.

<YouTube video="ai-data-sources-external" title="Video of the Elasticsearch, Azure AI Search and PostgreSQL data sources" />

The video above shows the external source types: an Elasticsearch data source from the first field to a real answer, and the Azure AI Search and PostgreSQL forms.

The data source list now follows the deployments-style creation flow. **Add data source** opens a modal that lists the available source types. Built-in options include:

- **Search index profile** — the existing Orchard-managed source-index flow
- **Elasticsearch** — read directly from an external Elasticsearch index
- **Azure AI Search** — read directly from an external Azure AI Search index
- **PostgreSQL** — read directly from a PostgreSQL table
- **Web** — populated by [web crawlers](web-crawlers.md) that scrape public websites

After you choose a source type from the modal, the create screen keeps that source type fixed for the new data source instead of showing it as another editable field. When **Search index profile** is selected, the editor shows the Orchard-managed source index picker and excludes internal AI-managed index types such as **AI Documents**, **AI memory**, and other **Data source** knowledge-base indexes so only valid source indexes appear in the selector.

The **Source index** and **Destination Index** selectors group profiles by the provider's localized display name (for example **Azure AI Search** instead of the internal provider key) so multi-provider setups are easier to scan.

The editor shows source-specific inputs first, then the shared **Search index profile** section, and finally the shared **Field mapping** section at the bottom. Only the source-specific section changes between **Search index profile**, **Elasticsearch**, **Azure AI Search**, and **PostgreSQL**.

Existing data sources keep working without manual changes. Older records that did not store a source type are treated as **Search index profile** sources by default, and the migration backfills that value for persisted data.

## Configuration

### Site Settings

The **Data sources** section of **Settings** → **Artificial intelligence** holds the global data source defaults:

- **Default strictness** — Default strictness level for search relevance (1–5).
- **Default top documents** — Default number of documents to retrieve (3–20).

Preemptive retrieval is controlled by **Enable preemptive retrieval-augmented generation (RAG)** in the **Default orchestrator** section of the same page. When tools are disabled on a profile, preemptive RAG is always active regardless of this setting.

### Data Source Settings

Each data source can be configured with:

- **Source type** — Chosen when you create the data source from the modal and then kept fixed for that mapping.
- **Source settings** — The source index, external connection, or table details for the selected source type.
- **Destination Index** — The AI KB index where chunked embeddings are stored.
- **Title Field** — Maps to the document title in search results.
- **Content Field** — Maps to the main text content for chunking and embedding.
- **Key Field** — Maps to the document reference ID for citations.

Provider-specific source types can add their own editor sections. The built-in external-source modules use the shared `CrestApps.Core` source descriptors plus Orchard display drivers and source handlers so custom modules can extend the same UI pattern with their own connection fields and runtime readers. For example, the Elasticsearch source now supports both self-managed and Elastic Cloud environments plus multiple authentication modes from the shared Core model.

## Filtering retrieval

The **Filter** field on the **Knowledge** tab of an AI profile, on the **Knowledge** panel of a chat interaction, and on a **Data source search** tool instance narrows the knowledge base search with an OData filter, for example `status eq 'active' and category eq 'docs'`. A profile and a chat interaction store it in `AIDataSourceRagMetadata.Filter`. The preemptive retrieval and the `search_data_sources` tool that the model calls both read it from the profile or the chat interaction, so both apply the same filter, strictness and retrieved document count.

The filter is checked with `IODataValidator` when it is saved. The profile editor shows *"Invalid filter value. It must be a valid OData filter."* on the field. A chat interaction saves its settings through the chat interaction hub, which rejects the whole save with the same message and keeps the settings the interaction had.

At search time, the filter is translated by the `IODataFilterTranslator` that is registered for the knowledge base index provider. When no translator is registered, the search runs without the filter and logs the warning *"No OData filter translator available for provider '…'. Filter will be ignored."*

| Knowledge base index | Filter support |
| --- | --- |
| **AI knowledge base index (Elasticsearch)** | Translated to an Elasticsearch query. See [Filters on an Elasticsearch knowledge base](elasticsearch.md#filters-on-an-elasticsearch-knowledge-base). |
| **AI knowledge base index (Azure AI Search)** | Not supported. The index declares no `filters` field, so no translator is registered and the filter is ignored with the warning above. |

### Which fields a filter can use

Each knowledge base chunk stores every field of its source document in a `filters` object. Write a field by its source name, for example `category eq 'docs'`: the translator adds the `filters.` prefix. A field that is already written as `filters.category` is not prefixed again. The typed knowledge columns `contentType`, `rootId`, `parentId` and `page` are not prefixed.

## Knowledge Source Behavior

When a data source (or uploaded documents) is attached to an AI profile or chat interaction, the system injects contextual instructions into the AI model's system prompt. The behavior depends on two settings:

### Preemptive RAG (Early Retrieval)

When preemptive RAG is on, the system automatically searches the knowledge base **before** the model generates a response. The retrieved context is injected directly into the system prompt so the model can use it immediately.

When preemptive RAG is off but the data source is still attached, the system injects instructions telling the model to **call search tools** (e.g., `search_data_sources`, `search_documents`) before answering. This gives the model the ability to search on demand instead of receiving pre-fetched context.

### IsInScope ("Limit Responses to Indexed Data")

On a profile or chat interaction, `IsInScope` is the **Restrict answers to retrieved data only** checkbox on the **Knowledge** tab.

| Preemptive RAG | IsInScope | Behavior |
| --- | --- | --- |
| On | On | Context injected. Model MUST only use provided context. No general knowledge. |
| On | Off | Context injected. Model uses context as primary source but may supplement with general knowledge. |
| Off | On | No pre-fetched context. Model MUST call search tools first. No general knowledge allowed. |
| Off | Off | No pre-fetched context. Model MUST call search tools first, then may use general knowledge if no results found. |

### Instruction Style

All instructions injected into the system prompt use a consistent bracket-header format:

- `[Data Source Context]` — Preemptive RAG context from data sources
- `[Uploaded Document Context]` — Preemptive RAG context from documents
- `[Knowledge Source Instructions]` — Tool search directives (when preemptive RAG is off)
- `[Scope Constraint]` — IsInScope enforcement (when no references found)
- `[Response Guidelines]` — General guidance for using context with fallback to general knowledge
- `[Rules]` — Numbered rules for utility prompts (chart generation, data extraction, etc.)

This consistent format helps models identify and follow section-specific instructions reliably across providers.

## Citation & Reference Tracking

When the AI model uses content from a data source, the system produces `[doc:N]` citation markers in the response text. Each marker maps to a reference with:

- **ReferenceId** — The source document key (e.g., a content item ID).
- **ReferenceType** — The type of the source index (e.g., the index profile type). This determines how links are generated for the reference.
- **Title** — The document title from the source index.

References are collected from both **preemptive RAG** (context injected before AI completion) and **tool-based search** (the `SearchDataSources` tool invoked by the AI model during conversation).

All reference indices are coordinated through a shared counter on `AIInvocationScope.Current`, ensuring that `[doc:N]` indices are unique across data source references, document references, and tool-invoked searches within the same request. See [AI Tools — Invocation Context](../tools.md#invocation-context-aiinvocationscope) for details.

### Custom Link Resolvers

By default, references are shown without links unless a link resolver is registered for the reference type. To generate links for a custom reference type, implement `IAIReferenceLinkResolver` and register it as a keyed service:

```csharp
services.AddKeyedScoped<IAIReferenceLinkResolver, MyCustomLinkResolver>("MyIndexType");
```

The resolver receives the `referenceId` and optional metadata, and returns a URL string (or `null` for no link).

## Recipes

### Creating a Data Source

```json
{
  "steps": [
    {
      "name": "AIDataSource",
      "DataSources": [
        {
          "DisplayText": "Articles",
          "Source": "SearchIndexProfile",
          "SourceIndexProfileName": "articles",
          "AIKnowledgeBaseIndexProfileName": "AIRagKnowledgeBase",
          "KeyFieldName": "ContentItemId",
          "TitleFieldName": "Content.ContentItem.DisplayText.Analyzed",
          "ContentFieldName": "Content.ContentItem.FullText"
        }
      ]
    }
  ]
}
```

Set `Source` to the registered source type you want to import. Built-in values include `SearchIndexProfile`, `AzureAISearch`, `Elasticsearch`, and `PostgreSQL` when the corresponding provider modules are enabled. Older recipes can omit `Source`, in which case import still defaults to `SearchIndexProfile`.

When **OrchardCore.Deployment** is enabled, the deployment-plan editor groups the **AIDataSource** export step under the **Artificial intelligence** category. The export leaves out API keys, passwords and connection strings, so enter them again after importing on another site.

## Provider Modules

Enable one of the following provider modules to get started:

- `CrestApps.OrchardCore.AI.DataSources.Elasticsearch`
- `CrestApps.OrchardCore.AI.DataSources.AzureAI`
- `CrestApps.OrchardCore.AI.DataSources.PostgreSQL`

Or enable the **[Web Crawlers](web-crawlers.md)** module (`CrestApps.OrchardCore.AI.WebCrawlers`) to scrape public websites into a **Web** data source.

## Keeping the AI KB index in sync

When your data source points to Orchard Core's built-in **Content** indexes, the module keeps the AI Knowledge Base (KB) index synchronized automatically by listening to content events and calling the shared `IAIDataSourceIndexingService`.

When the source index is updated directly in Elasticsearch or Azure AI Search, Orchard Core now raises `IDocumentIndexHandler` notifications after successful upserts and deletes. CrestApps.OrchardCore bridges those notifications into the shared CrestApps.Core `IAIDataSourceIndexingQueue`, so mapped knowledge-base indexes are refreshed automatically without custom provider-specific observer code.

This means the default synchronization flow is:

1. A source document is added, updated, or deleted through Orchard Core indexing.
2. The Orchard bridge queues a targeted data-source sync through `IAIDataSourceIndexingQueue`.
3. The Orchard queue batches the work for the current request and schedules `HttpBackgroundJob.ExecuteAfterEndOfRequestAsync(...)` from a deferred task.
4. The background job resolves the Orchard-specific `IAIDataSourceIndexingService` implementation, reindexes the mapped knowledge-base documents, and the nightly alignment task still repairs any drift that remains.

Synchronizing a **source** index profile from **Search** → **Indexing** also queues a full re-sync for every AI data source whose **Source index** matches that profile. This is the expected recovery path when you rebuild Orchard's built-in **Content** index and want the mapped `ai_knowledge_base_warehouse` documents regenerated from the rebuilt source index.

For manual recovery or one-off reprocessing of a single mapping, use the **Sync index** action in the data source's **Actions** menu under **Artificial intelligence** → **Data sources**.

### Restricted content stays out

A knowledge base answers anyone allowed to query its profiles, without the source's own access checks, so `DataSourceIndexingService` copies only documents everyone may read. Before indexing a source document, in a full sync and in a targeted one, it asks every `IIndexedDocumentVisibility` (`CrestApps.OrchardCore.Indexing`, registered with `AddIndexedDocumentVisibility<T>()`) whether the record is for everyone; one that isn't is skipped and its chunks are deleted, so a record restricted after it was indexed leaves at its next sync. Content Access Control registers one for content items: an item restricted to roles that leave out `Anonymous` isn't for everyone, and neither is a published item of a restricted type until its roles are indexed. The check uses the reference id, so for a content index keep the key field as the content item id.

### Deletion cleanup

When a data source is deleted (via the admin UI or programmatically), all of its document chunks are automatically removed from the master knowledge base index. The system uses `IDataSourceContentManager.DeleteByDataSourceIdAsync` of the knowledge base index provider, which leverages provider-native capabilities (Elasticsearch `DeleteByQuery`, Azure AI Search filter+batch delete) for efficient bulk removal. Cleanup is queued asynchronously so it does not block the admin UI.

When a content item is removed from a source index, the `DataSourceContentHandler` automatically removes its chunks from the KB index in real-time via a deferred task.

For Azure AI Search knowledge-base indexes created through the Data Sources feature, the generated field mappings now stamp explicit Orchard indexing keys alongside Azure field names so the initial sync can upsert chunks without null-key mapping failures, and older stored profiles backfill those keys when Orchard loads them for indexing.

## Knowledge base indexing requirements

Each data source requires a **Knowledge base index** that stores chunked document embeddings for vector search.

To populate the index correctly:

1. **Configure an AI provider connection with an embedding deployment:**
   - Navigate to **Artificial intelligence** → **Connections** in the admin dashboard.
   - Edit or create a connection (for example Azure OpenAI or OpenAI).
   - Set the embedding deployment to your embedding model (for example `text-embedding-ada-002` or `text-embedding-3-small`).
   - Save the connection.

2. **Configure the AI Knowledge Base Warehouse index:**
   - Navigate to **Search** → **Indexing** in the admin dashboard.
   - Find the **AI Knowledge Base Warehouse** index.
   - Edit it and select the embedding connection.
   - Save the index.

3. **Trigger a sync:**
   - Go to **Artificial intelligence** → **Data sources**.
   - Choose **Sync index** from each data source's **Actions** menu to index documents with embeddings.

:::note
Without an embedding connection, the AI Knowledge Base index remains empty and AI profiles using these data sources do not receive contextual documents.
:::
