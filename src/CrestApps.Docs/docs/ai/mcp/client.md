---
sidebar_label: MCP Client Integration
sidebar_position: 2
title: MCP Client Integration
description: Connect to remote and local MCP servers using SSE or Stdio transports.
user_manual:
  - user-manual/ai/mcp
  - user-manual/ai/tools-and-agents
---

# MCP Client Integration

The MCP Client features allow your Orchard Core application to connect to external MCP servers, enabling AI models to leverage additional tools and resources provided by those servers.

Two transport types are supported:

| Transport | Feature ID | Description |
|---|---|---|
| **Server-Sent Events (SSE)** | `CrestApps.OrchardCore.AI.Mcp` | Connect to remote MCP servers over HTTP. |
| **Standard Input/Output (Stdio)** | `CrestApps.OrchardCore.AI.Mcp.Stdio` | Connect to local MCP servers (e.g., Docker containers). |

---

## SSE Transport (Remote Servers)

| | |
| --- | --- |
| **Feature Name** | Model Context Protocol (MCP) Client |
| **Feature ID** | `CrestApps.OrchardCore.AI.Mcp` |

The **MCP Client Feature** enables your application to connect to remote MCP servers using standard HTTP requests with **Server-Sent Events (SSE)** transport, which allows real-time data flow between LLMs and external services.

The Orchard Core module composes the shared `CrestApps.Core.AI.Mcp` client registrations. The base feature enables the shared MCP client runtime with SSE transport, while the optional Stdio feature layers in the local-process transport separately.

### Connect to a Remote MCP Server

Connections are managed under **Artificial intelligence** → **Model context protocol** → **MCP hosts** (permission `ManageMcpConnections`). **Add connection** lists the registered transports; the **Server-Sent Events** connection has a **Title**, an **Endpoint** (the MCP server endpoint URL, e.g. `https://localhost:1234/`) and an **Authentication** method (see below). The admin steps are in the User Manual under [MCP connections](../../user-manual/ai/tools-and-agents.md#mcp-connections).

Only HTTP and HTTPS endpoints are accepted. A stored credential is used only for the server it was entered for: when you move the connection, or its OAuth token endpoint, to another scheme, host or port, enter the credential again and review the connection's tools again. A deployment plan holds the names of custom headers and environment variables, never their values.

### Authentication Types

When configuring an SSE connection, you can choose from the following authentication methods:

| Authentication Type | Description |
|---|---|
| **Anonymous** | No authentication required. Use for development or servers with no auth. |
| **API key** | Send an API key in a configurable HTTP header with an optional prefix. |
| **Basic authentication** | Standard HTTP Basic auth using username and password. |
| **OAuth 2.0 client credentials** | Obtain an access token via the OAuth 2.0 client credentials flow. |
| **OAuth 2.0 + private key JWT** | Authenticate using a signed JWT client assertion with the client credentials flow. |
| **OAuth 2.0 + mutual TLS (mTLS)** | Authenticate using a client certificate for mutual TLS with the client credentials flow. |
| **Custom Headers** | Provide raw HTTP headers as JSON for advanced scenarios. |

#### API Key

Provide the API key value and optionally configure:
- **Header name**: The HTTP header name (defaults to `Authorization`).
- **Key prefix**: A prefix prepended to the key (e.g., `Bearer`, `ApiKey`).

#### Basic Authentication

Provide a **Username** and **Password**. The credentials are Base64-encoded and sent in the `Authorization` header.

#### OAuth 2.0 Client Credentials

Configure the following:
- **Token endpoint**: The OAuth 2.0 token URL (e.g., `https://auth.example.com/oauth2/token`).
- **Client ID**: The application client identifier.
- **Client secret**: The application secret.
- **Scopes**: Optional space-separated list of scopes.

The module automatically acquires and caches access tokens using the `client_credentials` grant type.

#### OAuth 2.0 + Private Key JWT

Configure the following:
- **Token endpoint**: The OAuth 2.0 token URL.
- **Client ID**: The application client identifier.
- **Private key (PEM)**: The RSA private key in PEM format used to sign the JWT client assertion.
- **Key ID (kid)**: Optional key identifier included in the JWT header (required by some identity providers).
- **Scopes**: Optional space-separated list of scopes.

The module creates a signed JWT assertion using the private key and sends it to the token endpoint using the `urn:ietf:params:oauth:client-assertion-type:jwt-bearer` assertion type.

#### OAuth 2.0 + Mutual TLS (mTLS)

Configure the following:
- **Token endpoint**: The OAuth 2.0 token URL.
- **Client ID**: The application client identifier.
- **Client certificate (Base64 PFX)**: The Base64-encoded PFX/PKCS#12 client certificate.
- **Certificate password**: Optional password for the PFX certificate file.
- **Scopes**: Optional space-separated list of scopes.

The module authenticates to the token endpoint using the client certificate for mutual TLS authentication. A token endpoint that gives no complete answer within 100 seconds fails the call, as it does with the other OAuth 2.0 variants.

In the admin editor, **Token endpoint**, **Client ID**, and **Scopes** are shared across the OAuth 2.0 auth variants so the saved SSE connection keeps the values you enter when switching between OAuth-based authentication methods.

#### Custom Headers

For advanced scenarios, provide a JSON object of HTTP header key-value pairs. Use this when none of the standard authentication types fit your needs.

:::note
All sensitive credentials (API keys, passwords, client secrets, private keys, client certificates) are **encrypted at rest** using ASP.NET Core Data Protection and are **never included** in deployment exports.
:::

A stored credential belongs to the server it was entered for. When you change the scheme, host or port of the endpoint, the page asks for it again. A change of the **Token endpoint** does the same for the OAuth 2.0 credentials. Another path on the same server keeps them. To use the same Orchard Core secret for another server, you need the **View secrets** permission.

### SSE Recipe-Based Setup

You can also configure the SSE connection programmatically using a recipe:

```json
{
  "steps": [
    {
      "name": "McpConnection",
      "connections": [
        {
          "Source": "sse",
          "DisplayText": "Example server",
          "Properties": {
            "SseMcpConnectionMetadata": {
              "Endpoint": "https://localhost:1234/",
              "AuthenticationType": "ApiKey",
              "ApiKeyHeaderName": "Authorization",
              "ApiKeyPrefix": "Bearer",
              "ApiKey": "your-api-key-here"
            }
          }
        }
      ]
    }
  ]
}
```

:::warning
Sensitive values (ApiKey, BasicPassword, OAuth2ClientSecret, OAuth2PrivateKey, OAuth2ClientCertificate, OAuth2ClientCertificatePassword) provided in recipes are encrypted upon import. Do not include already-encrypted values in recipe files.
:::

---

## Stdio Transport (Local Servers)

| | |
| --- | --- |
| **Feature Name** | Model Context Protocol (MCP) Local Client |
| **Feature ID** | `CrestApps.OrchardCore.AI.Mcp.Stdio` |

The **Local MCP Client Feature** allows your application to connect to MCP servers running locally, typically in containers. It uses **Standard Input/Output (Stdio)** for communication — ideal for offline tools or running local services.

Enable the base **Model Context Protocol (MCP) Client** feature first, then add **Model Context Protocol (MCP) Local Client** when you need local-process transports.

:::warning[Local connections start processes on the server]
A stdio connection starts an operating-system process, so the feature is limited:

- It can be enabled on the **default tenant only**. A child tenant's administrator is not the host's operator, and no child tenant can start a process.
- Creating or changing a stdio connection, in the editor or through a recipe, needs the security-critical **Manage local (stdio) MCP connections** permission (`ManageMcpStdioConnections`). The setup recipe of the default tenant runs as the host and may carry one. Any other recipe, a background or deferred one included, needs a user with the permission; a recipe run with no user at all is refused. A recipe never changes the transport of an existing connection.
- The host can list the programs a connection may start under `CrestApps:AI:Mcp:Stdio:AllowedCommands`, for example `["npx", "docker"]`. A bare name matches as it is, or without an executable extension (`.exe`, `.cmd`, `.bat` or `.com`): with `npx` listed, `npx.cmd` runs but `npx.ps1` or `npx.anything` does not. A command written as a path, a drive-relative one such as `C:npx` included, is allowed only when that exact path is listed. On Windows the command runs through `cmd.exe`, which looks in the working directory before `PATH`, so a connection whose working directory holds a file its bare command would start (`npx.cmd` for `npx`) is refused. When the list is set, a connection may set only the environment variables listed under `CrestApps:AI:Mcp:Stdio:AllowedEnvironmentVariables`, for example `["GITHUB_TOKEN", "BRAVE_*"]`; an entry ending with `*` allows every name that starts with the rest, and an empty list allows none. A variable that changes which program runs or what it loads before its own code (`PATH`, `NODE_OPTIONS`, `PYTHONPATH`, `LD_PRELOAD`, `DOTNET_STARTUP_HOOKS`, package index URLs and the like) is allowed only when it is listed by its full name, never through a `*` entry. The list does not limit the arguments or the working directory: with `npx` allowed, `npx -y <package>` runs any package, so list a wrapper script with fixed arguments when that matters. An empty list allows any program.
:::

### Example: Global Time Capabilities with `mcp/time`

Let's equip your AI model with time zone intelligence using the [`mcp/time`](https://hub.docker.com/r/mcp/time) Docker image.

#### Step 1: Install Docker Desktop

Download and install [Docker Desktop](https://www.docker.com/products/docker-desktop), then launch the app.

#### Step 2: Pull the MCP Docker Image

1. Open Docker Desktop.
2. Search for `mcp/time` in the **Docker Hub** tab.
3. Click on the image and hit **Pull**.

#### Step 3: Add the Connection via Orchard Core

1. Open your Orchard Core project.
2. Navigate to **Artificial intelligence** → **Model context protocol** → **MCP hosts**.
3. Click the **Add connection** button.
4. Under the **Standard Input/Output** source, click **Add**.
5. Enter the following connection details:
   - **Title**: `Global Time Capabilities`
   - **Command**: `docker`
   - **Command arguments**:
     ```json
     ["run", "-i", "--rm", "mcp/time"]
     ```

These arguments are based on the official usage from the [`mcp/time` Docker Hub page](https://hub.docker.com/r/mcp/time).

### Stdio Recipe-Based Setup

Prefer configuration through code? Here's how to define the same connection using a recipe:

```json
{
  "steps": [
    {
      "name": "McpConnection",
      "connections": [
        {
          "Source": "stdIo",
          "DisplayText": "Global Time Capabilities",
          "Properties": {
            "StdioMcpConnectionMetadata": {
              "Command": "docker",
              "Arguments": [
                "run",
                "-i",
                "--rm",
                "mcp/time"
              ]
            }
          }
        }
      ]
    }
  ]
}
```

---

## Who may use a connection's tools

Each connection editor has a **Who may use it** card. Its rule (`McpConnectionAccessMetadata`) decides who is offered the connection's remote tools and who may call them, right before every call:

- **Who may call it**: holders of the connection's own permission (the default, `AccessMcpConnection_{connectionId}`, implied by **Access the tools of any MCP connection**), anyone, signed-in users, or holders of specific permissions.
- **What it does**: reaches outside the site unless you choose otherwise. Anyone is refused for connections that delete data or change security settings.
- **Requires approval**: a person approves each call. It is always on for tools that reach outside the site, delete data or change security settings.

The connection's own permission is only the fallback. It is listed on the **Roles** page while a rule falls back to it: the connection's rule is left on its default or is set to specific permissions but names none, or the rule of one of its single tools falls back to it, such as a tool that deletes data or changes security settings, which is never open to anyone. When every rule names other permissions or opens the tools to signed-in users or anyone, the connection's own permission isn't listed. **Access the tools of any MCP connection** is always listed.

The **Rules of single tools** card lists the tools you accepted and the tools that already have a rule. A tool left on **Same as the connection** uses the connection's rule; give a tool its own callers, permissions, kind or approval to override it, for example to open one read-only search tool to signed-in users. In a recipe, the overrides go under `Tools`, keyed by the remote tool's name:

```json
"Properties": {
  "McpConnectionAccessMetadata": {
    "Callers": "Permissions",
    "Permissions": ["ManageGitHubIssues"],
    "Kind": "External",
    "Tools": {
      "search_issues": { "Callers": "SignedInUsers", "Kind": "Read" }
    }
  }
}
```

## Review the tools of a connection

A remote server can add a tool or change what one does at any time, so a tool is offered to the AI only while the server lists it exactly as an administrator accepted it. Open a connection's **Tools** page (the **Tools** button on the connection list, or the link on its editor; creating a connection opens it):

- **New** tools were never accepted, and **Changed** tools have a different description or input than when they were accepted. Neither is offered until you accept it.
- **Removed** tools were accepted and the server no longer lists them. When the server does not answer, the accepted tools show as **Unknown** instead: they stay accepted, you can revoke them, and accepting them changes nothing until the server answers.
- **Will not be offered** marks a tool the AI never gets even once accepted: its input schema hides characters a person cannot see in a name, value or pattern, or the server lists more than 1,000 tools.
- Each tool shows its description, its inputs and, under **Full input schema**, the whole schema the pin covers: descriptions, enums and defaults in it can carry instructions to the AI too.
- Select tools and choose **Accept** to pin each one as the page showed it. A tool the server changed after the page loaded stays hidden until you review it again. Accepting a removed tool forgets it, but only when the server answers and still does not list it; when it does not answer, nothing is forgotten and the page says which tools were left as they were. **Revoke** stops offering the selected tools until they are accepted again.

The page lists what the server lists when you open it, and says when tools were last accepted or revoked, in your time zone. It needs **Manage MCP connections**. The accepted tools are stored in the connection's `McpConnectionToolPins`, which recipes and deployments carry.

A connection offers no tools until an administrator accepts them on this page: a new connection, and one saved before tools had to be accepted (it has no stored pins), alike. Its first listing is never trusted, so every tool it lists shows as **New** and the page says how many wait for your review. No chat or other request ever stores pins. Accepting stores only the tools you select; the others wait for review. A server listing more than 1,000 tools offers none, and its **Tools** page says so.

:::warning Upgrading
After upgrading, an MCP connection that has no accepted tools offers none to the AI until an administrator accepts them. Open the **Tools** page of each MCP connection and accept the tools it should offer.
:::

A rule on a single tool replaces the connection's callers for that tool, so it can open the tool to more people than the connection's other tools. A caller a single tool's rule lets in can use the connection, and is offered that tool alone.

---

## Create an AI Profile

After adding an MCP connection (SSE or Stdio), select it under **MCP connections** on the **Capabilities** tab of an AI profile (the chat interaction editor labels the section **MCP connections**). See [Create a profile](../../user-manual/ai/profiles.md#create-a-profile) and [AI Services](../overview.md#creating-ai-profiles).
