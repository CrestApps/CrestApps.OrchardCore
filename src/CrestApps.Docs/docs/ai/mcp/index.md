---
sidebar_label: Overview
sidebar_position: 1
title: Model Context Protocol (MCP)
description: Overview of MCP client and server support for integrating LLM applications with external tools and data sources.
user_manual:
  - user-manual/ai/mcp
  - user-manual/ai/tools-and-agents
---

# Model Context Protocol (MCP)

The [Model Context Protocol (MCP)](https://modelcontextprotocol.io/introduction) is an open standard that allows seamless integration between large language model (LLM) applications and external tools or data sources. Whether you're building an AI-enhanced IDE, a chat interface, or custom AI workflows, MCP makes it easy to supply LLMs with the context they need.

<YouTube video="ai-mcp" title="Video overview of the Model Context Protocol in the admin" />

The video shows how an administrator adds connections, shares tools and publishes prompts in the admin.

## Features Overview

CrestApps provides both **client** and **server** MCP support:

| Feature | Feature ID | Description |
|---------|-----------|-------------|
| [MCP Client Integration](client.md) | `CrestApps.OrchardCore.AI.Mcp` / `CrestApps.OrchardCore.AI.Mcp.Stdio` | Connect to remote (SSE) or local (Stdio) MCP servers |
| [MCP Server](server.md) | `CrestApps.OrchardCore.AI.Mcp.Server` | Expose Orchard Core AI capabilities to external MCP clients |
| [WebMCP](webmcp.md) | `CrestApps.OrchardCore.AI.WebMcp` | Register AI tools, per-content-item tools and page tools with the standard WebMCP API, and let the AI chat use every WebMCP tool the page the user has open exposes |

## Orchard admin surfaces

When the relevant features are enabled, Orchard adds these MCP screens under **Artificial Intelligence**:

- **Model context protocol** → **MCP hosts** (MCP Client feature)
- **Model context protocol** → **Prompts** (MCP Server feature)
- **Model context protocol** → **Resources** (MCP Server feature)

Using these screens is described in the User Manual under [Model Context Protocol (MCP)](../../user-manual/ai/mcp.md).

## Supported Capabilities

The MCP implementation supports the following capabilities:

| Capability | Client | Server | Description |
|-----------|--------|--------|-------------|
| **Tools** | Yes | Yes | Discover and invoke AI tools |
| **Prompts** | Yes | Yes | List and invoke prompts. Can be managed via the admin UI. |
| **Resources** | Yes | Yes | Access various data sources. Can be managed via the admin UI. |
| **Templated Resources** | Yes | Yes | Resources with URI variable placeholders that resolve dynamically |

## Resource Type Modules

Additional resource type handlers are available as separate modules:

- **[FTP/FTPS](ftp.md)** — Access files on FTP servers
- **[SFTP](sftp.md)** — Access files via SSH/SFTP

## Explore More MCP Servers

Looking for more MCP-compatible tools? Explore these resources:

- [Docker Hub: MCP Images](https://hub.docker.com/search?q=mcp)
- [MCP.so](https://mcp.so/)
- [Glama.ai MCP Servers](https://glama.ai/mcp/servers)
- [MCPServers.org](https://mcpservers.org/)
