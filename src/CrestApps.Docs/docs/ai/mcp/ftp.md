---
sidebar_label: FTP Resources
sidebar_position: 2
title: MCP FTP/FTPS Resource Handler
description: FTP and FTPS resource support for the MCP Server, allowing remote files on FTP servers to be exposed as MCP resources.
user_manual:
  - user-manual/ai/mcp
  - user-manual/ai/tools-and-agents
---

| | |
| --- | --- |
| **Feature Name** | Model Context Protocol (MCP) FTP Resource |
| **Feature ID** | `CrestApps.OrchardCore.AI.Mcp.Resources.Ftp` |

Provides FTP/FTPS resource support for the MCP Server, allowing remote files to be exposed as MCP resources.

## Overview

This module implements the `IMcpResourceTypeHandler` interface to handle `ftp://` URIs. It uses the [FluentFTP](https://github.com/robinrodricks/FluentFTP) library to connect to FTP servers and retrieve file content.

## Features

- **FTP and FTPS Support**: Connect to both standard FTP and secure FTPS servers
- **Credentials Protection**: Passwords are encrypted using `IDataProtector` when stored
- **Export Safety**: Passwords are automatically cleared during deployment export
- **MIME Type Detection**: Automatic MIME type detection based on file extension

## URI Pattern

```
ftp://{itemId}/{path}
```

- `{itemId}`: The unique identifier of the MCP resource
- `{path}`: The path to the file on the FTP server

## Configuration

When creating an FTP resource in the admin UI, you can configure:

| Field | Description |
|-------|-------------|
| **Host** | The FTP server hostname or IP address |
| **Port** | The FTP port (default: 21) |
| **Username** | FTP authentication username |
| **Password** | FTP authentication password (encrypted in storage) |
| **Use SSL** | Enable FTPS (FTP over SSL/TLS) |

The stored password is only sent to the server it was entered for. When you change the host or the port on the resource's page, weaken the encryption or accept any certificate, enter the password again, or remove the saved one.

## Usage

### Creating an FTP Resource via Admin UI

1. Navigate to **Artificial intelligence** → **Model context protocol** → **Resources**
2. Click **Add resource**
3. Select **FTP/FTPS** as the resource type
4. Fill in the connection details:
   - Display Text: A friendly name for the resource
   - URI: `ftp://auto-generated-id/path/to/file.txt`
   - Name: The MCP resource name
   - Host, Port, Username, Password, Use SSL
5. Save the resource

### Creating an FTP Resource via Recipe

```json
{
  "steps": [
    {
      "name": "McpResource",
      "Resources": [
        {
          "Source": "ftp",
          "DisplayText": "Remote Config File",
          "Resource": {
            "Uri": "ftp://resource-id/config/settings.json",
            "Name": "remote-config",
            "Description": "Configuration file from FTP server",
            "MimeType": "application/json"
          },
          "Properties": {
            "FtpConnectionMetadata": {
              "Host": "ftp.example.com",
              "Port": 21,
              "Username": "user",
              "Password": "",
              "EncryptionMode": "Explicit"
            }
          }
        }
      ]
    }
  ]
}
```

A connection with a username needs the encryption mode `Explicit` or `Implicit`. It is refused otherwise, because the password would be sent unencrypted, unless the host allows that.

A password given in the recipe is encrypted when it is imported. Leave it out or empty to keep the password the resource already has. A recipe that changes the host or the port must also bring the password, or name its [secret](../../modules/credentials-and-secrets.md): the stored one is removed, so it is never sent to another server. A recipe without a `Host` changes only the settings it brings. One with a `Host` replaces all of them, except the credentials it leaves out.

> **Note**: Passwords are not exported for security reasons. You must manually set the password after importing into a site that does not have the resource yet.

### The folder a resource reads under

The **Folder** field on the **Server** card (`RootPath` in `FtpConnectionMetadata`) is the folder on the server the resource reads under, such as `/public/reports`. A request can't reach outside it, and a folder with a segment made only of dots or spaces is refused when you save. A resource without a folder reads from the server's root, where every file the account can open is reachable, so set one on every resource.

A stored password is kept when the field is left blank only while the resource signs in to the same account on the same server: changing the host, the port or the user name, in the editor or in a recipe, drops it, and it must be entered again.

## Security Considerations

- **Password Encryption**: Passwords are encrypted at rest using ASP.NET Core Data Protection
- **Export Safety**: Passwords are automatically removed during deployment/recipe export
- **FTPS**: Use FTPS (SSL/TLS) when possible for encrypted connections
- **Firewall**: Ensure your server can reach the FTP host on the configured port

## Extending

To create a custom FTP resource handler, you can implement `IMcpResourceHandler` to handle additional events:

```csharp
public class CustomFtpMcpResourceHandler : IMcpResourceHandler
{
    public void Exporting(ExportingMcpResourceContext context)
    {
        // Handle export customization
    }
}
```

## Related Modules

- [MCP Server](index.md) - Core MCP Server functionality
- [MCP SFTP Resource](sftp.md) - SSH File Transfer Protocol support
