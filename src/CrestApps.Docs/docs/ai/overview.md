---
sidebar_label: AI Services
sidebar_position: 1
title: AI Services
description: Orchard Core foundational AI features, module composition, and admin setup guidance.
user_manual:
  - user-manual/ai/index
  - user-manual/ai/connections
  - user-manual/ai/profiles
---

# AI Services

| | |
| --- | --- |
| **Module** | `CrestApps.OrchardCore.AI` |
| **Primary feature IDs** | `CrestApps.OrchardCore.AI`, `CrestApps.OrchardCore.AI.Chat.Core`, `CrestApps.OrchardCore.AI.Chat.Api`, `CrestApps.OrchardCore.AI.ConnectionManagement` |

`CrestApps.OrchardCore.AI` is the Orchard foundation for the AI suite. It wires shared CrestApps.Core AI services into Orchard Core and adds the admin surfaces used by the rest of the AI modules.

## What this module adds in Orchard Core

- feature manifests and Orchard dependency wiring
- connection and deployment management UI
- AI profile management and site settings
- recipe, workflow, and admin integration points
- Orchard-aware configuration and startup registration

For the reusable framework pieces underneath those features, see **[CrestApps.Core AI documentation](https://core.crestapps.com/docs/core/ai-core)**.

This page is the Technical Manual overview: features, configuration sources and module composition. For day-to-day work in the admin screens, see the User Manual, starting at [AI features at a glance](../user-manual/ai/index.md).

## Enable the core AI features

The base AI module exposes multiple Orchard features:

| Feature ID | Purpose |
| --- | --- |
| `CrestApps.OrchardCore.AI` | Base AI services and shared admin wiring |
| `CrestApps.OrchardCore.AI.Chat.Core` | Profile-driven chat services and session processing |
| `CrestApps.OrchardCore.AI.Chat.Api` | REST endpoints for AI chat and completion access |
| `CrestApps.OrchardCore.AI.ConnectionManagement` | Provider connection management UI |

In a typical Orchard setup:

1. Enable **AI Services**.
2. Enable **AI Connection Management**.
3. Enable one or more provider modules such as OpenAI, Azure OpenAI, Azure AI Inference, or Ollama.
4. Add feature modules such as AI Chat, AI Chat Interactions, Documents, Data Sources, MCP, A2A, or Memory as needed.

## Where to manage AI in the Orchard admin

Once enabled, the main AI screens are available under **Artificial intelligence**:

| Admin screen | Permission | User Manual |
| --- | --- | --- |
| **Artificial Intelligence** → **Provider connections** | `ManageProviderConnections` | [Connections and deployments](../user-manual/ai/connections.md) |
| **Artificial Intelligence** → **Deployments** | `ManageAIDeployments` | [Connections and deployments](../user-manual/ai/connections.md) |
| **Artificial Intelligence** → **Personas** | `ManageAIPersonas` | [AI Personas](personas.md) |
| **Artificial Intelligence** → **Profiles** | `ManageAIProfiles` | [AI profiles](../user-manual/ai/profiles.md) |
| **Artificial Intelligence** → **Templates** | `ManageAIProfileTemplates` | [Templates](../user-manual/ai/prompt-templates.md) |
| **Artificial Intelligence** → **Tool instances** | `ManageAIToolInstances` | [Tools and agents](../user-manual/ai/tools-and-agents.md) |
| **Settings** → **Artificial Intelligence** | `ManageAIProfiles` | [Connections and deployments](../user-manual/ai/connections.md#choose-the-default-models) |

The [AI features at a glance](../user-manual/ai/index.md) page in the User Manual has a screencast that tours these screens.

## Common module combinations

| Goal | Enable these areas |
| --- | --- |
| Manage providers and AI profiles | AI Services + one or more [provider modules](providers/index.md) |
| Add profile-driven chat | AI Services + [AI Chat](chat.md) |
| Add ad-hoc chat sessions | AI Services + [AI Chat Interactions](chat-interactions.md) |
| Add retrieval over uploaded documents | AI Services + [Documents](documents/index.md) |
| Add retrieval over external indexes | AI Services + [Data Sources](data-sources/index.md) |
| Add model-to-tool connectivity | AI Services + [MCP](mcp/index.md) or [A2A](a2a/index.md) |

## Key admin surfaces

After enabling the relevant features, Orchard Core exposes AI management in the admin UI, including:

- AI settings under **Settings** → **Artificial intelligence**
- feature enablement under **Tools** → **Features**
- AI connection and deployment editors
- AI profile editors used by chat, agents, and related modules
- submit-based AI list screens that keep **Enter** support and now expose a visible **Go** button next to the search box on screens such as AI Profiles, AI Templates, AI Provider Connections, and Chat Interactions
- shared client-side list screens that keep dedicated header rows visually attached to the list, including filtered no-result states on AI connections, deployments, A2A connections, data sources, and MCP management pages

## Configuration sources

The Orchard AI modules support both shell configuration and site settings.

### Shell configuration example

Use `appsettings.json` when you want startup defaults for Orchard-hosted AI behavior:

```json
{
  "OrchardCore": {
    "CrestApps": {
      "AI": {
        "DefaultParameters": {
          "Temperature": 0,
          "MaxOutputTokens": 800
        }
      }
    }
  }
}
```

This configuration is useful for default completion parameters. Provider-specific connection examples are documented on the individual [provider pages](providers/index.md).

### Site settings

Use **Settings** → **Artificial intelligence** for tenant-managed options such as:

- preemptive memory retrieval
- orchestrator defaults
- distributed caching and OpenTelemetry overrides

The page is made of cards contributed by the enabled features. The **General** card holds **Enable preemptive memory retrieval**, **Maximum iterations per request** (capped by the host), **Enable distributed caching** and **Enable OpenTelemetry**. The other cards are **Default deployments**, **Prompt security**, **Visitor identity**, **Default orchestrator**, **Data sources**, **Chat interactions**, **Documents**, **Memory**, **Admin widget**, **Copilot**, **Claude**, **MCP server** and **WebMCP**; each is described on the page of the feature that adds it. The User Manual explains the ones administrators change in the browser, starting at [Choose the default models](../user-manual/ai/connections.md#choose-the-default-models).

## Creating AI profiles

Once at least one provider is configured, create AI profiles from **Artificial intelligence** → **Profiles** and attach the capabilities you need for that profile, such as:

- documents
- data sources
- MCP connections
- A2A connections
- memory
- prompt templates
- agent access
- deployment and model selection

AI profile templates and related display drivers extend the profile editor automatically when their corresponding features are enabled.

The editor's cards, tabs and fields are described in the User Manual under [AI profiles](../user-manual/ai/profiles.md).

## Recipes, deployment, and workflows

<YouTube video="ai-export-import" title="Video overview of exporting and importing the AI setup" />

This module also wires Orchard integrations beyond the admin UI:

- recipe steps for AI profiles, profile templates, and deployments
- Orchard deployment plan support
- workflow activities for profile-based and direct AI completion
- workflow events for chat-session extraction, closure, and post-processing

### Move the AI setup to another site

<YouTube video="ai-export-import" title="Video of building an AI deployment plan, exporting it and importing it" start={52} end={162} />

Enable **OrchardCore.Deployment** (and the same AI features on both sites), then open **Tools** → **Deployments** → **Plans**, add a plan, and add the steps you need under **Artificial Intelligence**: **AI provider connections**, **AI deployments**, **AI profiles**, **AI profile templates**, **AI Tool Instances**, **AI Data Sources**, and the **MCP connections**, **MCP prompts** and **MCP resources** steps. Each step exports every item (**Include all**) or only the ones you pick. Put the steps in this order: connections, deployments, tool instances and data sources, then profiles, because profiles point at the others.

Click **Execute** on the plan and choose **File Download** to get the result as a file, then import it on the other site with **Tools** → **Deployments** → **JSON import** (paste a recipe) or **Package Import** (upload the file). Treat the exported file as sensitive, re-enter any secret that was left out, and run the knowledge syncs again on the new site: uploaded files and indexed content are not part of these steps.

When a recipe updates an AI provider connection (OpenAI, Azure OpenAI or Azure AI Inference) and leaves out the API key, or gives it blank as an export does, the stored key is kept while the endpoint stays on the same server. When the recipe changes the endpoint to another server without giving a key, the connection is saved without one, a warning is logged, and the recipe reports that the key is missing if the connection signs in with an API key. Give the key of the new server in the recipe, or enter it on the connection's page.

The same rule holds for a recipe that updates:

- **An AI deployment with its own address and key** (Azure Speech, Cartesia or ElevenLabs). A deployment without an address uses its provider's default one, so giving it an address counts as moving it.
- **An AI data source** (Elasticsearch or Azure AI Search), for each of its credentials. A recipe's `Properties` replace the stored settings, so repeat the ones to keep, `EnvironmentType` included for Elasticsearch: only the credentials can be left out.

For these records the logged warning is the only sign that a stored credential was removed. An export never holds these credentials, not even encrypted, so enter them again after importing on another site. Give a credential in a recipe in clear text; it is stored protected for a deployment. Encrypted text, such as from an export of an earlier version, is left out with a warning, and the knowledge API refuses it for data sources, file sources and web crawlers.

## Upgrade migrations that skip records

The AI and AI Data Sources upgrades move older profiles, deployments, connections, chat sessions and data sources onto the current records. A record that cannot be moved is skipped and logged with its ID (`MigrationSkipReport`), and the migration also keeps a summary through `IMigrationSkipLog` (`CrestApps.OrchardCore.Core`). While a summary is kept, people with **Manage AI profiles** see a warning on admin pages naming each migration and how many records it skipped, with a **Dismiss** button. The log lists each record and why. Another module's migration takes part by calling `services.AddMigrationSkipLog()` and `await report.LogSummaryAsync(serviceProvider)`.

## Framework references

The modules in this repository build on **CrestApps.Core**. Framework-oriented topics such as service APIs, orchestration loops, response handlers, tool registration, and programmatic host composition are documented on the Core site:

- [AI core](https://core.crestapps.com/docs/core/ai-core)
- [AI profiles](https://core.crestapps.com/docs/core/ai-profiles)
- [Tools](https://core.crestapps.com/docs/core/tools)
- [Response handlers](https://core.crestapps.com/docs/core/response-handlers)
- [Orchestration](https://core.crestapps.com/docs/orchestration/)

## Next steps

1. Configure one or more [AI Providers](providers/index.md).
2. Choose a UI surface with [AI Chat](chat.md) or [AI Chat Interactions](chat-interactions.md).
3. Add optional capabilities such as [Memory](memory.md), [Documents](documents/index.md), [MCP](mcp/index.md), or [A2A](a2a/index.md).
