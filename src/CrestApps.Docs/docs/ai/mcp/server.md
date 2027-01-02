---
sidebar_label: MCP Server
sidebar_position: 4
title: MCP Server
description: Expose Orchard Core AI tools, prompts, and resources through the Model Context Protocol.
user_manual:
  - user-manual/ai/mcp
  - user-manual/ai/tools-and-agents
---

| | |
| --- | --- |
| **Feature Name** | Model Context Protocol (MCP) Server |
| **Feature ID** | `CrestApps.OrchardCore.AI.Mcp.Server` |

Exposes Orchard Core AI tools through the MCP protocol, enabling external MCP-compatible clients to connect and invoke AI capabilities.

## Overview

The **MCP Server Feature** allows your Orchard Core application to expose its AI tools and capabilities to external MCP clients. It serves the **Streamable HTTP** transport defined by the current MCP specification, which carries both request/response traffic and server-sent event streams over a single endpoint.

The Orchard Core server feature builds on the shared `AddCoreAIMcpServer()` registrations from `CrestApps.Core.AI.Mcp`, then layers Orchard-specific prompt, resource, admin, and permission services on top.

When **OrchardCore.Deployment** is enabled, the deployment-plan editor groups the MCP **Connection**, **Prompt**, and **Resource** export steps under the **Artificial intelligence** category.

## Supported Capabilities

The MCP server exposes the following capabilities:

| Capability | Description |
|-----------|-------------|
| **Tools** | AI tools and configured [tool instances](../tool-instances.md) that you explicitly opt in are exposed as MCP tools that clients can discover and invoke. Nothing is exposed by default. |
| **Prompts** | The MCP prompts you pick are exposed so clients can list and invoke them via `ListPrompts` and `GetPrompt`. Prompts can be added and managed via the admin UI. None are exposed by default. |
| **Resources** | The MCP resources you pick are exposed, allowing clients to read various data sources. Resources can be added and managed via the admin UI. None are exposed by default. |
| **Templated Resources** | Resources with URI variable placeholders (e.g., `{fileName}`, `{contentType}`) that resolve dynamically based on client requests |
| **Agent Skills** | The Orchard Core [Agent Skills](#agent-skills) are served as they are written, with the MCP Skills extension. |

## Tool exposure

Tool exposure is **opt-in**. Nothing is listed or callable by default: the server only exposes the AI tools and configured [tool instances](../tool-instances.md) that you explicitly allow. The allow-list is enforced by both the list and the call handlers, so a tool that is not exposed can neither be discovered nor invoked.

You configure the exposed tools from the **Settings** → **Artificial intelligence** page, on the **MCP server** card. The card has two ways to control exposure:

- **Expose all tools except destructive and security ones** — when enabled, every *selectable* tool and every configured tool instance is exposed, except **Destructive** and **Security** ones, and the selection below is ignored. System tools and hidden tools are never exposed, even in this mode. Enabling it hides the **Tools** and **Tool instances** selectors, because the selection no longer applies. Use this only when you trust every client of the server. Only a user with **Access any AI tool** (`AccessAnyAITool`) can turn it on or off; for anyone else the checkbox is disabled and saving keeps its value.
- **Tools** and **Tool instances** selectors — when the switch is disabled (the default), only the tools and tool instances you select are exposed. The selectors list only the tools and instances the current user is allowed to pick, exactly like the AI Profile editor. A tool someone with more access selected stays selected: it is shown greyed out, and saving neither removes it nor adds a tool the user may not pick.

Both code-registered tools and stored tool instances participate in the same allow-list, so you can, for example, expose a documentation search instance without exposing any content-editing tools. A tool instance is treated exactly like a code tool: these settings decide whether it is exposed, and its own [Who may use it](../tool-instances.md#who-may-use-an-instance) rule decides which clients see it in the list and may call it, checked for each caller on both.

A tool or tool instance that requires approval is never exposed, whatever the settings say, and the selectors don't list it, because nobody can approve a call an MCP client makes directly. **Destructive**, **External** and **Security** tools require approval by default, and so do **HTTP API request** instances.

The settings are stored as site settings, so a change takes effect after the tenant reloads — the settings page shows a reload warning when you save.

## Prompt and resource exposure

Prompts and resources are opt-in too. On the **Exposed prompts and resources** card of the MCP server settings, tick the prompts and resources clients may list and use, or turn on **Expose all prompts** or **Expose all resources**, which also expose the ones added later. Only a user with **Access any AI tool** can turn the *Expose all* options on or off. A prompt or resource that is deleted drops out of the list when the card is saved. A name that code or a recipe set and the catalog does not list is shown as unavailable; a user with **Access any AI tool** may untick it, and for anyone else it is kept. A recipe sets them with `ExposeAllPrompts`, `Prompts` (prompt names), `ExposeAllResources` and `Resources` (resource ids) in the `McpServerSettings` of a `Settings` step.

## Hosts and origins

The **Hosts and origins** card protects the server from DNS rebinding and from web pages calling it from a visitor's browser. **Allowed hosts** lists the host names the server answers to (any host when empty), and **Allowed origins** lists the web origins, such as `https://app.example.com`, whose pages may call it; a request with another `Origin` header is refused with `403`. A client that is not a browser sends no `Origin` and is not affected. A recipe sets `AllowedHosts` and `AllowedOrigins`.

### Usage case: expose documentation sites to MCP clients

A common reason to run an MCP server is to let an external AI agent answer questions from your documentation. The [documentation search sources](../tool-instances.md#the-documentation-search-sources) let you declare a documentation site as a tool instance and scan it on demand, and the MCP server then exposes only the instances you choose.

The following steps expose three documentation sites — [core.crestapps.com](https://core.crestapps.com), [orchardcore.crestapps.com](https://orchardcore.crestapps.com), and [docs.orchardcore.net](https://docs.orchardcore.net) — to MCP clients:

1. Enable the **AI Tool Instances** feature (`CrestApps.OrchardCore.AI.ToolInstances`). This registers the built-in documentation search sources alongside the HTTP API request source.
2. Navigate to **Artificial intelligence** → **Tool instances** and add one instance per site. All three sites are Docusaurus sites that publish a standard `sitemap.xml`, so use the **Documentation search (sitemap)** source for each:
   - **Name** `crestapps-core-docs`, **Description** "Search the CrestApps Core documentation.", **Base URL** `https://core.crestapps.com`.
   - **Name** `crestapps-orchardcore-docs`, **Description** "Search the CrestApps OrchardCore documentation.", **Base URL** `https://orchardcore.crestapps.com`.
   - **Name** `orchardcore-docs`, **Description** "Search the Orchard Core framework documentation.", **Base URL** `https://docs.orchardcore.net`.

   On each instance's **Who may use it** card, choose who may call it: **Anyone** suits a public documentation site, or keep **Holders of its own permission** and grant that permission to the roles your MCP clients sign in with.
3. Enable the **MCP server** feature and configure its authentication.
4. Navigate to **Settings** → **Artificial intelligence**, open the **MCP server** card, leave **Expose all tools except destructive and security ones** disabled, and select the three documentation instances under **Tool instances**. Save.

MCP clients now discover exactly three tools — one per documentation site — and can search each site on demand, while every other tool and instance stays private.

Because the sites are public, no headers, API keys, or credentials are involved. The first search of a site crawls it and caches the corpus, and later searches reuse the cache until the instance settings change.

## Authentication and authorization

The MCP server supports these authentication modes:

| Mode | Description | Use case |
| --- | --- | --- |
| `OpenId` | OpenID Connect authentication via the `Api` scheme | Production environments |
| `ApiKey` | Predefined API key authentication | Simple integrations and testing |
| `None` | No authentication required | Local development only |

When `OpenId` is used, you can also require the `AccessMcpServer` permission for an additional authorization check.

The mode also decides which tools a client may call. Some tools [need a permission](../tools.md#who-may-call-a-tool), and a client holds one only through its roles:

- With `OpenId`, the client has the roles of the user or the OpenID application it signs in as.
- With `None`, the client is a visitor, with the permissions of the **Anonymous** role.
- With `ApiKey`, the client acts as a visitor too, unless **The settings key acts as** on the **Authentication** card names a role: the client then has exactly that role's permissions, but not the **Authenticated** role's. Only a user who holds every permission of a role may pick it, and the **Administrator** role, or any role that holds the site owner permission, is never offered. `KeyRoleName` sets it in a recipe; a role that does not exist or may not be chosen is ignored and logged. Each call with a role is logged with the role it ran as. The [API keys of the AI API](../conversations-api.md#api-keys) can have roles, but the MCP server does not accept them.

Do not grant a manage permission to the **Anonymous** or the **Authenticated** role to change that: it opens the admin pages and the APIs behind the permission to everyone who has the role. Create a role for the MCP clients with only the permissions their tools need, and pick it as the role the settings key acts as. See [Visitors and MCP clients](../tools.md#visitors-and-mcp-clients).

### OpenID access tokens for this server

With `OpenId`, the server accepts only an access token issued for it: the token's audience (`aud`) must be the server's URL, such as `https://example.com/mcp` (with the tenant's path, if any), or the **Token audience** set on the **Hosts and origins** card. A token issued for another API of the site gets `401` with `error="invalid_token"`, and the server never passes a client's token on to another service. In Orchard Core's OpenID server, add a scope whose resource is that URL and let the client application request it, or set **Token audience** to the resource your tokens already carry.

The server's URL comes from the site's **Base URL** under **Settings → General**. Without one, it comes from the request only when **Allowed hosts** (or ASP.NET Core's `AllowedHosts`, unless it is `*`) is set and the request's host is one of them, or a loopback name (`localhost`, `127.0.0.1`, `[::1]`) on a request that comes from the server's own machine, since the `Host` header alone can name any host. Behind a reverse proxy on the same machine, set the site's base URL or turn on forwarded headers, so a remote client is not taken for a local one. Without a trusted URL, the metadata below is not published (`404`) and a `401` does not point to it. With `OpenId`, every token is refused until the base URL, the allowed hosts or a token audience is set. The settings page shows a warning while none is, and refuses to save a change of the authentication type, the allowed hosts or the token audience that leaves it so.

The server publishes its OAuth protected resource metadata (RFC 9728) at `/.well-known/oauth-protected-resource/mcp`: the resource URL (always the server's URL, which a client checks against the URL it called, also when a token audience is set), the authorization server (the site itself unless **Authorization server** is set), the scopes clients ask for (**Scopes**, `OpenIdScopes` in a recipe) and that tokens go in the `Authorization` header. A `401` answer names that address in its `WWW-Authenticate` header, so an MCP client can find where to sign in. A client credentials token from another authorization server is treated as a service, not a person, when it shows it is one: its subject is its client ID, Microsoft Entra ID marks it `idtyp=app` (an optional claim to turn on in the app registration), an Entra ID token without `idtyp` carries app roles (`roles`) and no delegated scopes (`scp`) along with its client (`appid` or `azp`) and tenant (`tid`), Keycloak signs it in as the client's service account (a `preferred_username` that starts with `service-account-`), or Auth0 marks it `gty=client-credentials` or gives it the subject `<client_id>@clients`. A subject equal to the object ID (`oid`) is not taken as a sign, because an Azure AD B2C user's subject is their object ID. A server that marks application tokens in another way should put the client ID in the subject, or its applications count as signed-in users.

## Rate limit

With Orchard Core's **Rate Limits** feature on, each caller may make 600 calls a minute to this endpoint; more get `429 Too Many Requests`. The endpoint belongs to the `ai-mcp-server` rate-limit group, so a **Group** policy under **Tools** → **Rate Limits** can set a stricter limit for it. The limiter runs before the endpoint checks the caller's credentials, so a client that sends an API key or an access token is counted by its IP address, and clients behind one address share the limit; a signed-in browser user is counted by user.

## Configuration

You can configure the MCP server from the admin **Settings** → **Artificial intelligence** page (on the **MCP server** card) without redeploying. The stored site settings are also the source of the [tool exposure](#tool-exposure) allow-list.

For deployment scenarios, the same options can be set in `appsettings.json`, which overrides the stored site settings:

```json
{
  "OrchardCore": {
    "CrestApps": {
      "AI": {
        "McpServer": {
          "AuthenticationType": "OpenId",
          "RequireAccessPermission": true
        }
      }
    }
  }
}
```

### Configuration options

| Option | Type | Default | Description |
| --- | --- | --- | --- |
| `AuthenticationType` | `string` | `OpenId` | Authentication type: `OpenId`, `ApiKey`, or `None` |
| `ApiKey` | `string` | `null` | API key for `ApiKey` authentication. A key set here is compared as given and wins over the key of the settings page, which keeps only the hash of its key or reads it from an [Orchard Core secret](../../modules/credentials-and-secrets.md). A secret is read again every 5 seconds, so a changed key is used within 5 seconds |
| `RequireAccessPermission` | `bool` | `true` | Whether to require the `AccessMcpServer` permission in `OpenId` mode |
| `ExposeAllTools` | `bool` | `false` | When `true`, every non-hidden tool and tool instance is exposed except destructive and security ones, which `Tools` must still name. A tool or instance that requires approval is never exposed |
| `Tools` | `string[]` | `[]` | The allow-list of tool and tool instance names exposed when `ExposeAllTools` is `false`. Matching is case-insensitive |
| `SessionMode` | `string` | `StatefulForInitializeClients` | How the Streamable HTTP transport tracks sessions: `StatefulForInitializeClients`, `Stateful`, or `Stateless`. Read from `appsettings.json` only, when the tenant starts. See [Sessions](#sessions) |

### Authentication types

#### OpenId

Uses Orchard Core OpenID authentication through the `Api` scheme.

```json
{
  "OrchardCore": {
    "CrestApps": {
      "AI": {
        "McpServer": {
          "AuthenticationType": "OpenId",
          "RequireAccessPermission": true
        }
      }
    }
  }
}
```

#### ApiKey

Uses a configured API key. Clients can send the key as `Bearer your-api-key`, `ApiKey your-api-key`, or the raw key value.

A key entered on the **MCP server** settings card is not stored: the site keeps only its SHA-256 hash and compares the hash of each key a client sends, in constant time. An entered key needs at least 32 characters; **Generate** creates a strong random key in the browser and shows it once. Copy the key before you save, because it can't be shown again; the card then only says that a key is set, and entering a new key replaces it. The hash is part of the site settings, so it goes along in a settings export; a long random key keeps it from being guessed back. A key stored in plain text by an earlier version is replaced with its hash when the site is upgraded, so clients keep working with the same key. A recipe may still give `ApiKey` in plain text in the `McpServerSettings` of a `Settings` step; the import keeps only its hash, also in the recipe that turns the MCP server on, and the server uses the imported settings at once. A recipe can also give `ApiKeyHash`, the lowercase hexadecimal SHA-256 hash of the key, to keep the key itself out of the file. The 32-character minimum is checked only on the settings card: a shorter key from a recipe or from `CrestApps:AI:McpServer:ApiKey` still works, and the site logs a warning each time it reads one. Replace such a key with a generated one.

A key in the shell configuration, as below, is compared as given:

```json
{
  "OrchardCore": {
    "CrestApps": {
      "AI": {
        "McpServer": {
          "AuthenticationType": "ApiKey",
          "ApiKey": "your-secure-api-key-here"
        }
      }
    }
  }
}
```

#### None

Use only for local development and testing.

```json
{
  "OrchardCore": {
    "CrestApps": {
      "AI": {
        "McpServer": {
          "AuthenticationType": "None"
        }
      }
    }
  }
}
```

## Getting started

1. Enable **Model Context Protocol (MCP) Server** under **Tools** → **Features**.
2. Choose and configure an authentication mode.
3. Grant the `AccessMcpServer` permission when you use `OpenId` with access checks enabled.
4. Opt in the tools and tool instances to expose from **Settings** → **Artificial intelligence** on the **MCP server** card. Nothing is exposed until you select it (or enable **Expose all tools except destructive and security ones**).
5. Connect an MCP client to the server endpoint.

## MCP endpoint

The server exposes a single **Streamable HTTP** endpoint at `/mcp` (prefixed with the tenant URL prefix when one is configured):

| Endpoint | Method | Description |
| --- | --- | --- |
| `/mcp` | POST | Sends a JSON-RPC message. The response is either a single JSON payload or a `text/event-stream` the client reads until the request completes. |
| `/mcp` | GET | Opens the server-to-client event stream for an established session. |
| `/mcp` | DELETE | Ends the session. |

Example request:

```text
POST /mcp
Authorization: Bearer <your-token-or-api-key>
Accept: application/json, text/event-stream
```

:::note
The deprecated HTTP+SSE transport from the 2024-11-05 specification — a `GET /mcp/sse` stream paired with
`POST /mcp/message` — is **not** mapped. Point clients at `/mcp` instead. A client that only speaks the
older transport cannot connect to this server.
:::

### Sessions

By default the server keeps a session for each client that starts with the `initialize` handshake, so the client gets an `Mcp-Session-Id` and can use `GET /mcp` and `DELETE /mcp`. Clients that use the `2026-07-28` protocol revision or later are served without a session, and get `405 Method Not Allowed` for `GET` and `DELETE`, because that revision has no sessions.

A session lives in the memory of the node that created it. When the site runs on several nodes, either route a client's requests to the same node (session affinity), or set `SessionMode` to `Stateless`. In `Stateless` mode no client gets a session, and `GET` and `DELETE` are not mapped. Set `Stateful` to give every client a session, which makes newer clients fall back to the `initialize` handshake.

```json
{
  "OrchardCore": {
    "CrestApps": {
      "AI": {
        "McpServer": {
          "SessionMode": "Stateless"
        }
      }
    }
  }
}
```

### When changes are stored

Each tool, prompt and resource request runs in a shell scope of its own, in every session mode:

- What a tool saves through the services it is given is stored before the client gets the answer. A tool whose changes can't be stored when it is done, for example because someone else changed the same record, answers with an error.
- When a tool throws or answers with an error (`isError`), or its changes can't be stored when it is done, they are undone, and work it deferred (see below) doesn't run. What a tool commits itself, does in a scope of its own or does outside the database, such as an email it sent, stays.
- When a tool that failed had committed a part of its work with the session it is given, what it changed in the database after its last commit is undone; a document that is kept in a file, or only in the cache, stays. Work it deferred before that commit, or right after it, runs. Work it deferred once it had started to change something again doesn't. That also undoes a record about the committed part that is saved after the commit, such as a webhook delivery, and it is not sent: save such a record together with the change it is about. An Audit Trail event that a module records right after a commit is stored with it. The log has one warning for such a call, with the name of the tool. A deferred task that collects the changes of the whole request runs for all of them, so it should read the stored records again.
- A tool that saves its changes itself, finds that they can't be stored and answers with a text has not failed: work it deferred runs, as after every other Orchard Core request. Defer such work after the save, or call `AIToolInvocation.ReportFailure()` so the answer is an error.
- Work that has to run although the call failed, such as a notice about the failure or about something stored in a session of its own, or removing a file whose record was not saved, is deferred with `DeferredWork.AddEvenWhenUndone`.
- Work a tool defers until its scope ends (`ShellScope.AddDeferredTask`), such as sending a webhook or updating a search index, runs after the client got the answer. When it fails, the log says so, and the answer stays as it was.
- The answer is sent before the deferred work starts, but the response, a stream of events, ends when that work is done: a client that reads the response to its end before it looks at the answer waits for it too. Give long work to a background task instead. A job that a tool queues with `HttpBackgroundJob` starts when the HTTP request is over, and Orchard Core drops it when the request goes on for more than 60 seconds: queue it at the end of the tool, or in a deferred task.
- The request runs as the caller who sent it, with the permissions they have at that moment, also when an earlier request of the same session came with others.
- When a client with a session closes the connection, its request goes on as the same caller, and its changes are stored. The client stops a request with `notifications/cancelled`. Without a session, closing the connection cancels the request. The changes of a canceled request are undone when the tool stops for it. Once the tool is done, its changes are stored, also when the client cancels or leaves during the commit.
- With the **Audit Trail** feature on, tool calls are recorded in the **AI tools** category, also the ones that were refused or failed. A call that was done, but whose request failed after it, for example because its changes could not be stored, is recorded as called with the reason `request_failed`. The events are written when the request ends; the log names each call and its caller at the `Information` level as soon as the call ends.

## Example client configuration

### OpenId

```json
{
  "mcpServers": {
    "orchard-core": {
      "transport": {
        "type": "http",
        "url": "https://your-orchard-site.com/mcp",
        "headers": {
          "Authorization": "Bearer <your-oauth-token>"
        }
      }
    }
  }
}
```

### ApiKey

```json
{
  "mcpServers": {
    "orchard-core": {
      "transport": {
        "type": "http",
        "url": "https://your-orchard-site.com/mcp",
        "headers": {
          "Authorization": "ApiKey <your-api-key>"
        }
      }
    }
  }
}
```

### None

```json
{
  "mcpServers": {
    "orchard-core": {
      "transport": {
        "type": "http",
        "url": "http://localhost:5000/mcp"
      }
    }
  }
}
```

## Prompt Support

MCP **Prompts** are reusable prompt templates that MCP clients can discover and invoke. They allow you to define pre-configured system or user messages that external AI agents can request on demand — for example, a "summarize" prompt that instructs the model to summarize a given document, or a "translate" prompt that translates text into a target language.

Prompts are listed by clients via `ListPrompts` and invoked via `GetPrompt`, which returns the prompt messages for the client to include in its conversation.

### Managing Prompts via Admin UI

Prompts are managed under **Artificial Intelligence** → **Model context protocol** → **Prompts** (permission `ManageMcpPrompts`; the menu appears only when the MCP Server feature is enabled). **Add prompt** opens an editor with:

- **Title**: a human-readable name shown in the admin list
- **Name**: a unique identifier for the prompt, used by MCP clients to reference it
- **Description**: optional text that helps clients understand what the prompt does
- **Arguments**: optional named arguments (name, title, description, required) that clients supply; message content can reference them as `{{argName}}`
- **Messages**: one or more messages, each with a **Role** (**User** or **Assistant**) and **Content**. Messages are returned in order when a client calls `GetPrompt`

See also [Share prompts](../../user-manual/ai/mcp.md#share-prompts) and [Share your tools with other AI apps](../../user-manual/ai/mcp.md#share-your-tools-with-other-ai-apps) in the User Manual.

Prompts can also be registered programmatically in code or imported via recipes.

## Agent Skills

The server serves every Orchard Core skill of [CrestApps.AgentSkills](https://github.com/CrestApps/CrestApps.AgentSkills) through the [MCP Skills extension](https://modelcontextprotocol.io/extensions/skills/overview) (`io.modelcontextprotocol/skills`). A skill tells an AI agent how to do one kind of Orchard Core work, such as writing a recipe or a content type. Each file arrives as it is written: nothing is split into prompts or rewritten.

- A client that supports the extension lists the skills with `skills/list` and loads only the ones it needs.
- The files of a skill are resources at `skill://<skill-name>/<file-path>`, such as `skill://orchardcore-recipes/SKILL.md`, and are read with `resources/read`. They are not in `resources/list`, which holds only the resources you expose.
- The most used skills are listed first, followed by the `orchardcore-skill-index` skill, which names all the others, because some clients show only the first 100 skills of a server.
- The skills are public documentation and hold nothing from your site, so the prompt and resource settings above don't apply to them. Clients still have to pass the server's [authentication](#authentication-and-authorization).

## Resource Support

MCP **Resources** represent data that MCP clients can read. A resource has a URI that the client uses to request its content. Resources come in two flavors:

- **Static Resources**: Have a fixed URI with no variable placeholders (e.g., `recipe-schema://abc123/recipe`). They return the same data every time and appear in `ListResources`.
- **Templated Resources**: Have a URI containing `{variable}` placeholders (e.g., `file://abc123/{fileName}`). The client fills in the variables when reading the resource. These appear in `ListResourceTemplates` and allow dynamic content resolution.

Resources can be:
- Created and managed via the admin UI under **Artificial intelligence** → **Model context protocol** → **Resources**
- Registered programmatically in code
- Discovered and accessed by external MCP clients

### Managing Resources via Admin UI

<YouTube video="ai-mcp-resources" title="Video overview of MCP resources in the admin" />

Resources are managed under **Artificial Intelligence** → **Model context protocol** → **Resources** (permission `ManageMcpResources`; the menu appears only when the MCP Server feature is enabled). **Add resource** opens **Available resource types**; each type defines what kind of data the resource serves and which URI variables are available. The editor then has:

- **Display text**: a friendly name for the resource shown in the admin list
- **Name**: the MCP resource name, used by clients to identify the resource
- **Path**: the path portion of the URI. For templated resources, include variable placeholders from the supported variables list shown in the UI (e.g., `{fileName}`, `{contentType}`). The editor shows the resulting full URI
- **Description**: optional text that helps clients understand the resource
- **MIME type**: the content type of the resource (e.g., `application/json`, `text/plain`)
- type-specific fields, such as the connection settings of the FTP/FTPS and SFTP types

The system automatically constructs the full URI by prepending the scheme and a unique resource ID to your path. For example, if you select the **File** resource type and enter `{fileName}` as the path, the full URI might be `file://abc123/{fileName}`.

### Built-in Resource Types

| Type | Supported Variables | Description |
|------|---------------------|-------------|
| **File** (`file`) | `{providerName}`, `{fileName}` | Files from the tenant's `App_Data/Sites/{tenant}/McpFiles` folder, or from a named file provider a module registers (see below); paths outside the folder, links that leave it, dot-prefixed files and files over the size limit are refused |
| **Media** (`media`) | `{path}` | Orchard Core media library files the caller may view. The folder permissions are checked while the **Secure Media** feature is on; without it, media files are public. |
| **Content item** (`content-item`) | `{contentItemId}`, `{contentItemVersionId}` | Fetch a specific content item the caller may view, by ID or version. Drafts and older versions need the permission to preview or edit the item. |
| **Content type** (`content-type`) | `{contentType}`, `{page}` | List the published content items of a type that the caller may view, 50 at a time (see [below](#content-types-with-more-than-50-items)) |
| **Recipe schema** (`recipe-schema`) | *(none)* | Full JSON schema for all recipe steps |
| **Recipe step schema** (`recipe-step-schema`) | `{stepName}` | JSON schema for a specific recipe step |
| **Recipe** (`recipe`) | `{recipeName}` | Recipe content by name |
| **FTP/FTPS** (`ftp`) | `{path}` | Remote files via FTP (separate module) |
| **SFTP** (`sftp`) | `{path}` | Remote files via SSH (separate module) |

### How URI Patterns Work

Each resource instance has a URI that is auto-constructed by the system as:

```
{source}://{itemId}/{path}
```

- **`{source}`**: the resource type name (e.g., `file`, `content-item`, `recipe`)
- **`{itemId}`**: the auto-generated resource instance identifier
- **`{path}`**: the user-defined path portion with optional variable placeholders

When creating a resource in the admin UI, you only provide the **path** portion. The system automatically prepends the scheme and resource ID.

### Content types with more than 50 items

A **Content type** resource answers with one page of at most 50 published items, the latest published first. When more items follow, the answer has a second, plain-text content that ends with the address of the next page:

```
More items of this type follow: read page 2 at content-type://abc123/Article?page=2
```

The client reads that address, and goes on. Only an answer without an address ends the list. Items the caller may not view are left out after a page is read, so a page can hold fewer than 50 items, or none, and still name the next page while more items follow. A caller who may view only some items, such as their own, reaches them by following the addresses.

When a page has no item for the caller and no more items follow, the second content is `This page has no items you can view.` That is also the answer for a content type without items, for a name that no type has, and for a page after the last one.

The address of a page depends on the path of the resource:

| Path | First page | Page 2 |
|------|------------|--------|
| `{contentType}` | `content-type://abc123/Article` | `content-type://abc123/Article?page=2` |
| `{contentType}/{page}` | `content-type://abc123/Article/1` | `content-type://abc123/Article/2` |

- A path that ends with `{contentType}` needs no change. Don't add `{page}` to a resource that clients already read: with `{contentType}/{page}`, an address without a page, such as `content-type://abc123/Article`, is refused. Add a second resource instead.
- A path with something after `{contentType}`, such as `list/{contentType}/all`, has no place for a page unless it has `{page}`. Without it, a client gets only the first page, and is told that `{page}` is missing when more items follow.
- A page is a whole number from 1 to 200; any other page is refused. When items are left after page 200, the second content says that the list ends there.
- Only `?page=` directly after the content type is read as a page. Any other query after the type counts as part of its name, so the page has no items.

### Where File resources read from

A **File** resource without a `{providerName}` reads from the tenant's own `App_Data/Sites/{tenant}/McpFiles` folder. Create the folder and put in it only the files you want to share; until it exists, no file is found. Paths that leave the folder, and dot-prefixed, hidden and system files, are refused.

A `{providerName}` selects a provider a module registered in code. An unknown name is reported as not found:

```csharp
services.Configure<McpFileProviderOptions>(options =>
{
    options.AddProvider("handbook", sp => new PhysicalFileProvider("/srv/handbook"));
});
```

The MCP client chooses the file name, so everything a provider can reach is readable by every client allowed to read resources. Never register the content root or the application data folder: they hold `appsettings.json`, connection strings, keys and every tenant's database. Earlier versions read **File** resources from the content root; the files of such a resource now have to be moved into the `McpFiles` folder.

### Registering Custom Resource Types

You can register custom resource types with their handlers:

```csharp
services.AddMcpResourceType<DatabaseResourceTypeHandler>("database", entry =>
{
    entry.DisplayName = S["Database"];
    entry.Description = S["Query data from databases."];
    entry.SupportedVariables =
    [
        new McpResourceVariable("table") { Description = S["The database table name."] },
        new McpResourceVariable("id") { Description = S["The row ID to fetch."] },
    ];
});
```

Implement the handler by extending `McpResourceTypeHandlerBase`:

```csharp
public class DatabaseResourceTypeHandler : McpResourceTypeHandlerBase
{
    public DatabaseResourceTypeHandler() : base("database") { }

    protected override Task<ReadResourceResult> GetResultAsync(
        McpResource resource,
        IReadOnlyDictionary<string, string> variables,
        CancellationToken cancellationToken)
    {
        variables.TryGetValue("table", out var table);
        variables.TryGetValue("id", out var id);
        // Query database and return results
    }
}
```

### Recipe Support

Resources can be exported and imported via recipes:

```json
{
  "steps": [
    {
      "name": "McpResource",
      "Resources": [
        {
          "Source": "file",
          "DisplayText": "Product Handbook",
          "Resource": {
            "Uri": "file://handbook/{fileName}",
            "Name": "product-handbook",
            "Description": "Product handbook pages",
            "MimeType": "text/markdown"
          }
        }
      ]
    }
  ]
}
```

### Example

The video below shows a chat interaction calling a tool of this site through an MCP connection.

<YouTube video="ai-chat-interactions-knowledge-and-mcp" title="Video of a chat that calls the tools of an MCP server" start={218} end={258} />

### Who may list and read a prompt or a resource

The prompt and resource editors have a **Who may use it** card. Its rule (`McpCapabilityAccessMetadata`) decides which MCP clients see the prompt or resource in their list and may read it: holders of its own permission (the default, `AccessMcpPrompt_{id}` or `AccessMcpResource_{id}`, implied by **Access any MCP server prompt** or **Access any MCP server resource**), anyone, signed-in users, or holders of specific permissions. The prompt's or resource's own permission is only the fallback: it is listed on the **Roles** page while the rule is left on its default, or is set to specific permissions but names none, and not while the rule names other permissions or opens the prompt or resource to signed-in users or anyone. The "any" permissions are always listed. The MCP server's settings must expose the prompt or resource too. Recipes and deployments carry the rule in `Properties.McpCapabilityAccessMetadata`.

## Security considerations

- Use `OpenId` in production environments.
- Treat API keys as secrets and rotate them periodically.
- Do not use `None` outside local development.
- Keep `RequireAccessPermission` enabled in `OpenId` mode when you want an extra authorization layer.
- Every tool [declares who may call it](../tools.md#who-may-call-a-tool), and that is checked for the user the client calls as. What a client may call depends on how it signs in: see [Visitors and MCP clients](../tools.md#visitors-and-mcp-clients). A tool instance's [Who may use it](../tool-instances.md#who-may-use-an-instance) rule is checked the same way. Control access to the server through the authentication mode, the API key or `AccessMcpServer`, and expose only the tools its clients need. Tenant boundaries still apply.

## Troubleshooting

### Connection refused

- Verify the MCP Server feature is enabled.
- Verify the configured authentication mode matches the client request.
- In `OpenId` mode, make sure API authentication is configured.
- In `ApiKey` mode, verify the configured API key matches the request.

### Tools, prompts, or resources do not appear

- Verify the required Orchard Core and CrestApps features are enabled.
- Check that the expected AI tools, prompts, or resources are registered.
- Confirm the tool or tool instance is opted in on the **MCP server** card under **Settings** → **Artificial intelligence** (or that **Expose all tools except destructive and security ones** is enabled; it leaves out **Destructive** and **Security** tools). Tools are not exposed until you select them.
- A tool or tool instance that requires approval is never exposed, and the selectors don't list it. An instance that reads or changes data can have **Requires approval** turned off on its **Who may use it** card; one that reaches outside the site, deletes data or changes security settings always requires it.
- Check that the client's user, or its roles, may use the tool or instance: a tool's rule and an instance's **Who may use it** rule hide it from clients that may not call it.

### Configuration does not apply

- Verify the `OrchardCore:CrestApps:AI:McpServer` path in `appsettings.json`.
- Restart the application after changing configuration.
- Confirm the JSON syntax is valid.

## Related documentation

- [MCP overview](/docs/ai/mcp)
- [MCP client](client.md)
- [FTP resource type](ftp.md)
- [SFTP resource type](sftp.md)
