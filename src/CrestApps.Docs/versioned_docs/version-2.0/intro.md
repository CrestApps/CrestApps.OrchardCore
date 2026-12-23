---
sidebar_label: Introduction
sidebar_position: 1
title: CrestApps Orchard Core Modules
description: Orchard Core modules, startup apps, and integration guidance built on top of the shared CrestApps.Core framework.
---

# CrestApps Orchard Core Modules

This site documents the **Orchard Core-specific** packages in `CrestApps.OrchardCore`: modules, feature IDs, admin configuration, startup apps, samples, and CMS integration guidance.

The shared platform underneath these modules is documented at **[core.crestapps.com](https://core.crestapps.com)**. Use that site for framework concepts such as orchestration internals, service APIs, tool pipelines, provider implementation details, or reusable .NET host guidance.

## What this documentation covers

- Orchard Core module installation and feature enablement
- Orchard admin settings, recipes, and CMS integration surfaces
- Orchard-specific AI, MCP, A2A, Documents, Data Sources, and Omnichannel modules
- Startup applications and sample apps in this repository

## Module groups

### Artificial Intelligence Suite

The AI modules add Orchard admin experiences and feature wiring on top of CrestApps.Core AI services.

- **[Artificial Intelligence Suite](ai/index.md)** - module map and Orchard-specific scope
- **[AI Services](ai/overview.md)** - foundational Orchard AI features and admin surfaces
- **[AI Chat](ai/chat.md)** - chat UI and profile-driven conversations
- **[AI Chat Interactions](ai/chat-interactions.md)** - ad-hoc chat experiences without requiring a profile
- **[AI Providers](ai/providers/index.md)** - provider modules such as OpenAI, Azure OpenAI, Azure AI Inference, and Ollama
- **[AI Documents](ai/documents/index.md)** - document upload, parsing, storage, and indexing modules
- **[AI Data Sources](ai/data-sources/index.md)** - external knowledge source integrations
- **[MCP](ai/mcp/index.md)** - Orchard Core MCP client, server, and resource modules
- **[A2A](ai/a2a/index.md)** - Orchard Core client and host support for the Agent-to-Agent protocol

### Standard modules

- **[Content Access Control](modules/content-access-control.md)**
- **[Recipes](modules/recipes.md)**
- **[Resources](modules/resources.md)**
- **[Roles](modules/roles.md)**
- **[SignalR](modules/signalr.md)**
- **[Time Zones](modules/time-zones.md)**
- **[Users](modules/users.md)**

### Omnichannel Communications

- **[Omnichannel overview](omnichannel/index.md)**
- **[Event Grid integration](omnichannel/event-grid.md)**
- **[Management UI](omnichannel/management.md)**
- **[SMS automation](omnichannel/sms.md)**

### Samples

- **[Samples overview](samples/index.md)**
- **[MCP client sample](samples/mcp-client.md)**
- **[A2A client sample](samples/a2a-client.md)**

## Start here

1. Follow **[Getting Started](getting-started.md)** to build the repo or add packages to your own Orchard solution.
2. Use the Orchard docs on this site to enable the right modules and configure the admin experience.
3. Jump to **[core.crestapps.com](https://core.crestapps.com)** when you need framework-level implementation guidance.
