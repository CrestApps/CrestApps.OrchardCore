---
sidebar_label: SFTP Resources
sidebar_position: 3
title: MCP SFTP Resource Handler
description: SFTP (SSH File Transfer Protocol) resource support for the MCP Server, allowing remote files on SFTP servers to be exposed as MCP resources.
user_manual:
  - user-manual/ai/mcp
  - user-manual/ai/tools-and-agents
---

| | |
| --- | --- |
| **Feature Name** | Model Context Protocol (MCP) SFTP Resource |
| **Feature ID** | `CrestApps.OrchardCore.AI.Mcp.Resources.Sftp` |

Provides SFTP resource support for the MCP Server, allowing remote files to be exposed as MCP resources using sftp:// URIs.

## Overview

This module implements the `IMcpResourceTypeHandler` interface to handle `sftp://` URIs. It uses the [SSH.NET](https://github.com/sshnet/SSH.NET) library to connect to SFTP servers and retrieve file content.

## Features

- **SFTP Support**: Connect to SFTP servers using SSH
- **Multiple Authentication**: Support for password and private key authentication
- **Credentials Protection**: Passwords and private keys are encrypted using `IDataProtector` when stored
- **Export Safety**: Sensitive credentials are automatically cleared during deployment export
- **MIME Type Detection**: Automatic MIME type detection based on file extension

## URI Pattern

```
sftp://{itemId}/{path}
```

- `{itemId}`: The unique identifier of the MCP resource
- `{path}`: The path to the file on the SFTP server

## Configuration

When creating an SFTP resource in the admin UI, you can configure:

| Field | Description |
|-------|-------------|
| **Host** | The SFTP server hostname or IP address |
| **Port** | The SSH port (default: 22) |
| **Host key fingerprint** | Required. The fingerprint of the server's host key, such as `SHA256:...` (see [Host key fingerprint](#host-key-fingerprint)) |
| **Username** | SSH authentication username |
| **Password** | SSH authentication password (encrypted in storage) |
| **Private key** | SSH private key for key-based authentication (encrypted in storage) |

The stored credentials are only sent to the server they were entered for. When you change the host, the port or the proxy on the resource's page, enter the password or the private key again. When you change the proxy, enter its password again too, or remove the saved one.

## Usage

### Creating an SFTP Resource via Admin UI

1. Navigate to **Artificial intelligence** → **Model context protocol** → **Resources**
2. Click **Add resource**
3. Select **SFTP** as the resource type
4. Fill in the connection details:
   - Display Text: A friendly name for the resource
   - URI: `sftp://auto-generated-id/path/to/file.txt`
   - Name: The MCP resource name
   - Host, Port, Host key fingerprint, Username, Password or Private Key
5. Save the resource

### Creating an SFTP Resource via Recipe

```json
{
  "steps": [
    {
      "name": "McpResource",
      "Resources": [
        {
          "Source": "sftp",
          "DisplayText": "Remote Log File",
          "Resource": {
            "Uri": "sftp://resource-id/var/log/app.log",
            "Name": "remote-log",
            "Description": "Application log from SFTP server",
            "MimeType": "text/plain"
          },
          "Properties": {
            "SftpConnectionMetadata": {
              "Host": "ssh.example.com",
              "Port": 22,
              "HostKeyFingerprint": "SHA256:...",
              "Username": "user",
              "Password": "",
              "PrivateKey": ""
            }
          }
        }
      ]
    }
  ]
}
```

Passwords, private keys and passphrases given in the recipe are encrypted when they are imported. Leave one out or empty to keep the value the resource already has. A recipe that changes the host, the port or the proxy must also bring them, or name their [secrets](../../modules/credentials-and-secrets.md): the stored ones are removed, so they are never sent to another server. The proxy password is only removed when the type, host or port of the proxy changes. A new host key fingerprint keeps them, so check the fingerprint before you import it. A recipe without a `Host` changes only the settings it brings. One with a `Host` replaces all of them, except the credentials it leaves out.

> **Note**: Passwords and private keys are not exported for security reasons. You must manually set them after importing into a site that does not have the resource yet.

## Host key fingerprint

The fingerprint proves that the site talks to your server and not to another one in between. A connection without one is refused, and so is a server that shows another key, so the credentials never go to a server that was not verified.

Ask the server's administrator for it, or read it yourself and check it with them:

```powershell
ssh-keyscan sftp.example.com | ssh-keygen -lf -
```

Copy the part that starts with `SHA256:`. To change the server's key without an interruption, enter the old and the new fingerprint, separated by a comma. SFTP [file sources](../file-sources.md#ftp-and-sftp-connectors) have the same field.

## Authentication Methods

### Password Authentication

Provide a username and password to authenticate with the SFTP server.

### Private Key Authentication

Provide a username and the contents of your private key file. The private key can be:
- RSA key
- DSA key
- ECDSA key
- Ed25519 key

For keys with a passphrase, include the passphrase in the password field.

## Security Considerations

- **Credential Encryption**: Passwords and private keys are encrypted at rest using ASP.NET Core Data Protection
- **Export Safety**: Sensitive credentials are automatically removed during deployment/recipe export
- **Key-Based Auth**: Prefer private key authentication over passwords when possible
- **Key Protection**: Keep private keys secure and consider using passphrase-protected keys
- **Firewall**: Ensure your server can reach the SFTP host on the configured port (typically 22)

## Extending

To create a custom SFTP resource handler, you can implement `IMcpResourceHandler` to handle additional events:

```csharp
public class CustomSftpMcpResourceHandler : IMcpResourceHandler
{
    public void Exporting(ExportingMcpResourceContext context)
    {
        // Handle export customization
    }
}
```

## Related Modules

- [MCP Server](index.md) - Core MCP Server functionality
- [MCP FTP Resource](ftp.md) - FTP/FTPS support
