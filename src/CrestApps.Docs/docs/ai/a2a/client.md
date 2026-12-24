---
sidebar_label: A2A Client (Agent Connections)
sidebar_position: 2
title: A2A Client Integration
description: Connect to remote A2A hosts to discover and use external AI agents.
user_manual:
  - user-manual/ai/a2a
  - user-manual/ai/tools-and-agents
---

# A2A Client Integration

| | |
| --- | --- |
| **Feature Name** | Agent-to-Agent (A2A) Client |
| **Feature ID** | `CrestApps.OrchardCore.AI.A2A` |

The A2A Client feature allows your Orchard Core application to connect to external A2A hosts, enabling AI models to discover and communicate with remote AI agents.

---

## Managing Agent Connections

### Add a Connection

Connections are managed under **Artificial intelligence** → **Agent to agent hosts** (permission `ManageA2AConnections`). Each connection has a **Title**, an **Endpoint** (the base URL of the A2A host, e.g. `https://agents.example.com`; the agent card is automatically resolved at `/.well-known/agent-card.json`), and an **Authentication** method. The admin steps are in the User Manual under [A2A connections](../../user-manual/ai/tools-and-agents.md#a2a-connections).

Each connection represents a single A2A host that may expose multiple agents through its agent card. A2A 1.0-style cards advertise protocol endpoints through `supportedInterfaces`; older cards that still expose a top-level URL are handled by the shared A2A client support.

:::note
The client sends messages to the connection's **Endpoint** itself, so for the A2A host of a CrestApps site, enter the site's address followed by `/a2a`, where the host answers. The client registers the **skills** of the agent card as tools, so the host must list its agents as skills: set `ExposeAgentsAsSkill` to `true` in the host's options (see [A2A Host](./host.md)).
:::

### Authentication Types

The A2A client supports the same authentication types available for MCP SSE connections:

| Type | Description |
|------|-------------|
| **Anonymous** | No authentication (default). |
| **API key** | Sends an API key via a configurable HTTP header with an optional prefix. |
| **Basic authentication** | Standard HTTP Basic authentication with username and password. |
| **OAuth 2.0 client credentials** | Acquires a Bearer token using the client credentials grant. |
| **OAuth 2.0 + private key JWT** | Uses a PEM-encoded private key to sign a JWT client assertion. |
| **OAuth 2.0 + mutual TLS (mTLS)** | Authenticates using a client certificate (PFX/PKCS#12). |
| **Custom Headers** | Sends arbitrary HTTP headers defined as a JSON object. |

Sensitive fields (API keys, passwords, secrets, private keys, certificates) are encrypted at rest using ASP.NET Core Data Protection.

A stored credential belongs to the server it was entered for. When you change the scheme, host or port of the endpoint, the page asks for it again. A change of the **Token endpoint** does the same for the OAuth 2.0 credentials. Another path on the same server keeps them. To use the same Orchard Core secret for another server, you need the **View secrets** permission.

The `A2AConnection` recipe step encrypts them too. A credential in clear text is encrypted whatever the case its name is written in, and encrypted text, such as from an old export, is not accepted.

An update that leaves a credential out or empty keeps the stored one while the connection stays on the same server. The additional headers are kept the same way when an update leaves them out, and so is the value of a header that comes without one; an empty object (`"AdditionalHeaders": {}`) removes them all.

An update that moves the endpoint, or the OAuth 2.0 token endpoint, to another scheme, host or port must bring the credential again; one that moves the endpoint must bring the additional headers again too. The stored ones are removed instead of being sent to the new server, and the step reports an error when the sign-in needs one of them.

For the OAuth-based options, **Token endpoint**, **Client ID**, and **Scopes** are shared across the OAuth 2.0 auth types in the editor and are preserved when you save the connection.

---

## Assigning Agent Connections to AI Profiles

Once connections are created, you can assign them to specific AI profiles, profile templates (Profile source), chat interactions, and the **AI Completion using Direct Config** workflow task: each of these editors has an **A2A connections** section on its **Capabilities** tab. The section only renders when at least one connection exists.

---

## Moving Connections to Another Site

With **Recipes**, the `A2AConnection` recipe step creates or updates connections, matched by `ItemId`. With **Deployment**, the **A2A connections** deployment step writes every connection as that recipe step. The credentials and the additional headers are left out; the names of the Orchard Core secrets a connection uses are kept. Enter the credentials on the other site, or create the secrets there first.

## How Agent Connections Work

When an AI profile has agent connections configured:

1. **Discovery**: The system fetches the agent card from each connected A2A host (cached for 15 minutes) and reads each agent endpoint from the card's supported interfaces.
2. **Tool Registration**: Each agent skill from the agent card is registered as an AI tool available to the model.
3. **Invocation**: When the AI model decides to use a remote agent, the `A2AAgentProxyTool` sends the message to the remote agent via the A2A protocol.
4. **Response**: The remote agent's response is returned to the AI model as tool output.

This means remote agents appear as callable tools to the AI model, just like local tools or MCP tools.

---

## Who may use a connection

Each connection editor has a **Who may use it** card. Its rule (`A2AConnectionAccessMetadata`) decides who is offered the connection's remote agents and who may call them, on every path:

- **Who may call it**: holders of the connection's own permission (the default, `AccessA2AConnection_{connectionId}`, implied by **Access the agents of any A2A connection**), anyone, signed-in users, or holders of specific permissions.
- **What it does**: reaches outside the site unless you choose otherwise. Anyone is refused for connections that delete data or change security settings.
- **Requires approval**: a person approves each call. It is always on for connections that reach outside the site, delete data or change security settings.

The connection's own permission is only the fallback: it is listed on the **Roles** page while the rule is left on its default, or is set to specific permissions but names none. When the rule names other permissions or opens the connection to signed-in users or anyone, it isn't listed. **Access the agents of any A2A connection** is always listed.

In a recipe, set it in the connection's `Properties`:

```json
"Properties": {
  "A2AConnectionAccessMetadata": {
    "Callers": "SignedInUsers",
    "Kind": "External",
    "RequiresApproval": true
  }
}
```

---

## Permissions

| Permission | Description |
|-----------|-------------|
| Manage A2A Connections | Required to create, edit, and delete A2A connections |
