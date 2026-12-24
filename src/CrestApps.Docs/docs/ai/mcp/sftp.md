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
| **Host key fingerprint** | Required. The fingerprint the server's host key must have, such as `SHA256:...` (see [Host key fingerprint](#host-key-fingerprint)) |
| **Username** | SSH authentication username |
| **Host key fingerprint** | Required. The server's host key fingerprint as `ssh-keygen -lf` prints it: `SHA256:...` (the prefix and the padding are optional), or the older MD5 form (`MD5:16:27:...`, or 32 hexadecimal digits). Separate several with commas, semicolons or spaces, such as while a key is being replaced. The editor accepts exactly the forms the connection matches. The connection is refused when it is missing or the server shows another key. |
| **Password** | SSH authentication password (encrypted in storage) |
| **Private key** | SSH private key for key-based authentication (encrypted in storage) |

The stored credentials are only sent to the server they were entered for. When you change the host, the port, the host key fingerprint or the proxy on the resource's page, enter the password or the private key again. When you change the proxy, enter its password again too, or remove the saved one.

## Usage

### Creating an SFTP Resource via Admin UI

1. Navigate to **Artificial intelligence** → **Model context protocol** → **Resources**
2. Click **Add resource**
3. Select **SFTP** as the resource type
4. Fill in the connection details:
   - Display Text: A friendly name for the resource
   - URI: `sftp://auto-generated-id/path/to/file.txt`
   - Name: The MCP resource name
   - Host, Port, Host key fingerprint, Username, Password or Private key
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
              "HostKeyFingerprint": "SHA256:+DiY3wvvV6TuJJhbpZisF/zLDA0zPMSvHdkr4UvCOqU",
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

`SftpConnectionMetadata` also takes the optional `MaxResourceBytes`, the most bytes one read downloads (5 MB when it is left out). It is set by a recipe only, and saving the resource in the admin keeps it.

## Host key fingerprint

The site connects only when the server shows a host key with the fingerprint you entered, so nobody who intercepts the connection can pose as the server and read the credentials. A resource without a fingerprint can't be saved in the admin, and one that a recipe imported without it never connects.

To get the fingerprint, run this command and copy the `SHA256:...` part of a line it prints:

```bash
ssh-keyscan -p 22 ssh.example.com | ssh-keygen -lf -
```

Compare it with the fingerprint the server's owner gives you. When you change the host or port, enter the fingerprint of the new server. When you add or change the fingerprint or the proxy of a saved connection, enter its password or private key again. To accept more than one key, such as during a key change, separate the fingerprints with commas. The older MD5 form is accepted too.

A stored password, private key or passphrase is kept when the field is left blank only while the resource signs in to the same account on the same server: changing the host, the port, the user name or the host key fingerprint, in the editor or in a recipe, drops them, and they must be entered again. The proxy password is kept while the proxy's type, host, port and user name are the same.

## Authentication Methods

### Password Authentication

Provide a username and password to authenticate with the SFTP server.

### Private Key Authentication

Provide a username and the contents of your private key file. The private key can be:
- RSA key
- DSA key
- ECDSA key
- Ed25519 key

For keys with a passphrase, enter it in the **Passphrase** field.

### The folder a resource reads under

The **Folder** field on the **Server** card (`RootPath` in `SftpConnectionMetadata`) is the folder on the server the resource reads under, such as `/public/reports`. A request can't reach outside it, and a folder with a segment made only of dots or spaces is refused when you save. A resource without a folder reads from the server's root, where every file the account can open is reachable, so set one on every resource.

## Security Considerations

- **Credential Encryption**: Passwords and private keys are encrypted at rest using ASP.NET Core Data Protection
- **Server check**: The site connects only to a server whose host key has the stored fingerprint
- **Stored credentials**: A stored password or key is used only for the server it was entered for; changing the host or port asks for it again
- **Export Safety**: Sensitive credentials are automatically removed during deployment/recipe export
- **Key-Based Auth**: Prefer private key authentication over passwords when possible
- **Key Protection**: Keep private keys secure and consider using passphrase-protected keys
- **Host key**: The connection trusts the server only when it shows the configured host key fingerprint, so a DNS change or someone on the network path can't stand in for it. A resource saved before the fingerprint existed fails until one is added.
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
