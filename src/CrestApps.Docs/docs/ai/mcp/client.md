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

The module authenticates to the token endpoint using the client certificate for mutual TLS authentication.

In the admin editor, **Token endpoint**, **Client ID**, and **Scopes** are shared across the OAuth 2.0 auth variants so the saved SSE connection keeps the values you enter when switching between OAuth-based authentication methods.

#### Custom Headers

For advanced scenarios, provide a JSON object of HTTP header key-value pairs. Use this when none of the standard authentication types fit your needs.

:::note
All sensitive credentials (API keys, passwords, client secrets, private keys, client certificates) are **encrypted at rest** using ASP.NET Core Data Protection and are **never included** in deployment exports.
:::

### SSE Recipe-Based Setup

You can also configure the SSE connection programmatically using a recipe:

```json
{
  "steps": [
    {
      "name": "McpConnection",
      "connections": [
        {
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

## Create an AI Profile

After adding an MCP connection (SSE or Stdio), select it under **MCP connections** on the **Capabilities** tab of an AI profile (the chat interaction editor labels the section **MCP connections**). See [Create a profile](../../user-manual/ai/profiles.md#create-a-profile) and [AI Services](../overview#creating-ai-profiles).
