---
sidebar_label: A2A Host
sidebar_position: 3
title: A2A Host
description: Expose Orchard Core Agent AI Profiles to external clients via the Agent-to-Agent protocol.
user_manual:
  - user-manual/ai/a2a
  - user-manual/ai/tools-and-agents
---

# A2A Host

| | |
| --- | --- |
| **Feature Name** | Agent-to-Agent (A2A) Host |
| **Feature ID** | `CrestApps.OrchardCore.AI.A2A.Host` |

The A2A Host feature exposes the AI profiles of type **Agent** that you pick as discoverable agents via the Agent-to-Agent protocol. External A2A clients can discover those agents and send messages to them.

## Exposed agents

No agent is exposed until you pick it. Go to **Settings** → **Artificial Intelligence** and, on the **A2A host** card, tick the agents A2A clients may use. **Expose all agents** exposes every agent profile, including the ones added later, except the built-in document agents, which work only on the documents of a chat; to expose one of those, turn the option off and tick it. Only a user with **Access any AI tool** can turn it on or off. Editing the card needs the **Manage the agents the A2A host exposes** permission.

A caller also has to be allowed to chat with an agent (**Query any AI profile**, or the profile's own query permission), and the agent's own [Who may use it](../agent.md) rule must let the caller in, as it does on the MCP server: an agent for signed-in users is never offered to a visitor, the host's API key or an OpenID application, even when the **Anonymous** role may query every profile, and an agent left on its default rule needs its own permission (`AccessAIAgent_{name}`, implied by **Access any AI agent**). The agent cards, the well-known card and every run list or run only the exposed agents the caller may use. Each run is checked against the agent's rule again right before the agent runs, and is recorded in the AI tool audit as a call of the agent through the A2A host, as an MCP client's call of an agent is; so is a request that names an exposed agent the caller may not use. A caller with the host's API key acts as a visitor, with the permissions of the **Anonymous** role, unless **The settings key acts as** on the **A2A host** card names a role (see [What the settings key may do](#what-the-settings-key-may-do)); a host set to no authentication acts as the **Anonymous** role too, which makes those agents public (the profile editor warns when such an agent has tools not marked safe for visitors). A request that names an agent (`?agent=` or the `agentName` message metadata) the caller may not use gets the same "not found" answer as a name no agent has; it never runs another agent instead. A recipe sets the same values with the `Settings` step:

```json
{
  "name": "Settings",
  "A2AHostSettings": {
    "ExposeAllAgents": false,
    "Agents": ["support-agent"],
    "KeyRoleName": null
  }
}
```

The agent card at `/.well-known/agent-card.json` reads the caller's API key or bearer token when the request sends one, so it lists the agents that caller may use; without credentials it shows what a visitor may use.

### What the settings key may do

**The settings key acts as** on the **A2A host** card says whose permissions a client with the API key of the shell configuration gets: **Visitor** (the default) gives it only what the **Anonymous** role may do, and a role gives it exactly that role's permissions, as if a person in that role had signed in, but without the **Authenticated** role's. Only a user who holds every permission of a role may pick it, and the **Administrator** role, or any role that holds the site owner permission, is never offered. A role saved by someone with more access stays and is shown locked. `KeyRoleName` sets it in a recipe; a role that does not exist, or that may not be chosen, is ignored and logged, and the key then acts as a visitor. Each call with a role is logged with the role it ran as.

---

## Agent Exposure Modes

The A2A Host supports two modes for how agents are exposed:

### Multi-Agent Mode (Default)

Each Agent AI Profile is exposed as its own independent agent card. The `/.well-known/agent-card.json` endpoint returns a **JSON array** of agent cards. Each card advertises a `supportedInterfaces` entry that points to `/a2a?agent={agentName}`.

### Skill Mode

When `ExposeAgentsAsSkill` is enabled, a single combined agent card is returned. All Agent AI Profiles are listed as **skills** within that card. Messages are routed using the `agentName` metadata field.

---

## Endpoints

When the A2A Host feature is enabled, the following endpoints become available:

| Endpoint | Description |
|----------|-------------|
| `/.well-known/agent-card.json` | Returns agent card(s) for discovery (array in multi-agent mode, single object in skill mode) |
| `/a2a` | The A2A JSON-RPC endpoint for sending messages to agents |
| `/a2a?agent={name}` | Routes to a specific agent in multi-agent mode |

The host emits A2A 1.0-style agent cards. Clients should read the endpoint URL from the card's `supportedInterfaces` collection instead of the deprecated top-level `url` field.

### Sending Messages

Messages sent to `/a2a` are routed to the appropriate agent based on:

1. **Query parameter routing** (multi-agent mode): The `?agent={name}` query parameter specifies the target agent.
2. **Metadata routing**: If the message includes `agentName` in its metadata, it routes to that specific agent.
3. **Default routing**: If no agent is specified, the message is routed to the first available agent.

---

## Authentication

The A2A Host supports the same authentication patterns as the MCP Server:

| Authentication Type | Description |
|---|---|
| **None** | No authentication required. Suitable for development environments. |
| **API key** | Clients must provide an API key for access. |
| **OpenId** | Clients authenticate using OpenID Connect tokens. Enable the OrchardCore OpenIddict server feature for automatic integration. |

### Configuration

Authentication is configured via shell configuration (e.g., `appsettings.json`):

```json
{
  "OrchardCore": {
    "CrestApps": {
      "AI": {
        "A2AHost": {
          "AuthenticationType": "None",
          "ApiKey": "your-api-key-here",
          "RequireAccessPermission": false,
          "ExposeAgentsAsSkill": false
        }
      }
    }
  }
}
```

| Setting | Type | Default | Description |
|---------|------|---------|-------------|
| `AuthenticationType` | `None` \| `ApiKey` \| `OpenId` | `OpenId` | The authentication method for the A2A endpoint |
| `ApiKey` | `string` | | The API key value (required when using `ApiKey` authentication). It is read only from the shell configuration, never stored in the site's database, and compared in constant time. Use at least 32 characters, as the MCP server's key needs: a shorter key still works, and the site logs a warning each time it reads one. |
| `RequireAccessPermission` | `bool` | `true` | When `true`, authenticated users must also have the `AccessA2AHost` permission |
| `ExposeAgentsAsSkill` | `bool` | `false` | When `true`, all agents are combined into a single card with skills instead of individual cards |

The `ApiKey` method gives every caller one shared key, which stands for no one in particular. The AI tools of the agents treat such a caller as a visitor who is not signed in, so a tool that checks the caller's permission refuses it. Use `OpenId` to give a client roles, and with them the permissions its tools need.

---

## Rate limit

With Orchard Core's **Rate Limits** feature on, each caller may make 600 calls a minute to this endpoint; more get `429 Too Many Requests`. The endpoint belongs to the `ai-a2a-host` rate-limit group, so a **Group** policy under **Tools** → **Rate Limits** can set a stricter limit for it. The limiter runs before the endpoint checks the caller's credentials, so a client that sends an API key or an access token is counted by its IP address, and clients behind one address share the limit; a signed-in browser user is counted by user. The agent card, `/.well-known/agent-card.json`, belongs to the same group.

## Permissions

| Permission | Description |
|-----------|-------------|
| Access A2A Host | Required when `RequireAccessPermission` is enabled in host options |
| Manage the agents the A2A host exposes | Edits the **A2A host** card under **Settings** → **Artificial Intelligence** |
