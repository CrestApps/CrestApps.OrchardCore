---
sidebar_label: MCP
title: Model Context Protocol (MCP)
description: Bring the tools of outside MCP servers to your AI assistants, and share your site's tools, prompts and files with other AI apps.
technical_manual:
  - ai/mcp/index
  - ai/mcp/client
  - ai/mcp/server
  - ai/mcp/ftp
  - ai/mcp/sftp
---

The **Model Context Protocol (MCP)** is a common standard for sharing tools and data with AI. It works in two directions:

- **Use outside tools.** An **MCP connection** brings the tools of an outside MCP server, such as a time-zone service or your company's internal tools, into the site. The assistants you choose can then use them.
- **Share your own.** The **MCP server** lets other AI apps, such as a desktop AI assistant, use the tools you select on this site. It can also offer **prompts** (ready-made instructions) and **resources** (files and data an app can read).

To give tools to an AI assistant in the web browser instead, on the pages a signed-in person opens, see [WebMCP](webmcp.md).

| | |
| --- | --- |
| **Menu** | **Artificial Intelligence** → **Model context protocol** → **MCP hosts**, Prompts, Resources; **Settings** → **Artificial Intelligence (the **MCP Server** section)** |
| **Permission** | Manage MCP connections; Manage MCP prompts; Manage MCP resources; Manage the MCP Server settings; Access the MCP Server (for apps that connect) |
| **Feature** | Model Context Protocol (MCP) Client; Model Context Protocol (MCP) Local Client; Model Context Protocol (MCP) Server; Model Context Protocol (MCP) FTP Resource; Model Context Protocol (MCP) SFTP Resource |

<AskYourAdmin />

<YouTube video="ai-mcp" title="Video overview of the Model Context Protocol" />

The video covers why a common standard for AI tools helps, how the MCP client and server fit together, and each task below except sharing resources, which has [its own video](#share-resources).

Each part is its own feature, so you only see the menus of the features that are turned on: **MCP hosts** comes with the client, and **Prompts** and **Resources** come with the server.

## Connect to an MCP server

<YouTube video="ai-mcp" title="Video of adding an MCP connection" start={96} end={151} />

1. Open **Artificial intelligence** → **Model context protocol** → **MCP hosts** and click **Add connection**.
2. In **Available sources**, click **Add** on the kind of server:
   - **Server-Sent Events**: a server on the web.
   - **Standard Input/Output**: a program that runs on the site's own server (see [below](#connect-to-a-local-program)).
3. Enter a **Title** and the **Endpoint**, which is the address of the server.
4. Choose the **Authentication** (see [Choose how to sign in](#choose-how-to-sign-in)).
5. Click **Save**. The connection's **Tools** page opens. The new connection offers no tools until you accept them there (see [Review and accept the tools](#review-and-accept-the-tools)).

Saving does not check the address or the key. The **Tools** page asks the server for its tools, so a wrong address or key shows up there: the page says that the server did not answer.

The list shows each connection with its **Connection type** and when it was **Last modified**. Use **Edit** to change one, **Tools** to review and accept the tools it offers, and **Delete** to remove it.

## Connect to a local program

<YouTube video="ai-mcp" title="Video of adding a local program connection" start={151} end={192} />

A **Standard Input/Output** connection starts a program on the site's own server instead of calling an address. It is available only when the **Model Context Protocol (MCP) Local Client** feature is on. Because it runs a program on your server, turn it on only when your technical team asks for it.

| Field | What it does |
| --- | --- |
| **Title** | The name shown in the list and on profiles. |
| **Command** | The command that starts the program. |
| **Command arguments** | Optional arguments for the command. |
| **Working directory** | Optional folder the program runs in. |
| **Environment variables** | Optional values the program needs. |

Your technical team provides the values for these fields.

## Choose how to sign in

<YouTube video="ai-mcp" title="Video of the authentication options of a connection" start={192} end={234} />

The **Authentication** list of a **Server-Sent Events** connection offers:

| Option | Use it when |
| --- | --- |
| **Anonymous (No authentication)** | The server is open to everyone or sits on a private network. |
| **API key** | The server wants a key in a header. Set the **Header name** (it defaults to `Authorization`), an optional **Key prefix** such as `Bearer`, and the **API key**. |
| **Basic authentication** | The server wants a **Username** and **Password**. |
| **OAuth 2.0 client credentials** | The site gets a token from a **Token endpoint** with a **Client ID** and **Client secret**, and optional **Scopes**. |
| **OAuth 2.0 + private key JWT** | The same, signing in with a **Private key (PEM)** and an optional **Key ID (kid)**. |
| **OAuth 2.0 + mutual TLS (mTLS)** | The same, signing in with a **Client certificate (Base64 PFX)** and an optional **Certificate password**. |
| **Custom headers (Advanced)** | The server asks for other headers, which you list under **Additional headers**. |

Secrets are stored securely and never shown again. When you edit a connection, leave a secret field blank to keep the stored value. When you change the scheme, host or port of the **Endpoint**, enter the credential again, because it was saved for the first server. The same goes for the **Token endpoint** of the OAuth 2.0 options.

## Review and accept the tools

A connection offers an assistant only the tools you accept. A server can add a tool, or change what one does, at any time, so a tool is offered only while the server lists it exactly as you accepted it.

1. Open **Artificial intelligence** → **Model context protocol** → **MCP hosts** and click **Tools** on the connection. Creating a connection opens this page for you, and the connection editor links to it.
2. Read each tool: its description, its inputs and, under **Full input schema**, everything the server tells the AI about it. That text can carry instructions to the AI, so accept only tools whose purpose you understand.
3. Select the tools the connection should offer, then choose **Accept**. Each tool is accepted exactly as the page showed it.

Each tool shows its state:

| State | What it means |
| --- | --- |
| **New** | The server lists it and nobody accepted it yet. It is not offered until you accept it. |
| **Changed** | Its description or inputs changed since it was accepted. It is not offered until you read it again and accept it. |
| **Accepted** | The server lists it as it was accepted, so it is offered under the connection's rules. |
| **Removed** | It was accepted, and the server no longer lists it. Accept it to forget it. |
| **Unknown** | It was accepted, but the server did not answer, so the page can't tell whether the server still lists it. It stays accepted. You can revoke it; accepting it changes nothing until the server answers. |
| **Will not be offered** | The assistant never gets it, even once accepted: its inputs hide characters a person cannot see, or the server lists more than 1,000 tools. |

To stop offering tools, select them and choose **Revoke**. They are offered again only after someone accepts them. The page says when tools were last accepted or revoked. A tool the server changed after you opened the page is not accepted: open the page again and review it.

:::warning[After an upgrade]
Connections made before tools had to be accepted offer no tools until their tools are accepted. After upgrading the site, open the **Tools** page of each MCP connection and accept the tools it should offer. A connection imported together with its accepted tools keeps them.
:::

## Choose who may use the tools

The connection editor has two cards that decide who may use the connection's tools. Every check happens again right before each call.

**Who may use it** sets the rule for all the tools of the connection:

- **Who may call it**: **Holders of its own permission** (the default; give the connection's own permission, or **Access the tools of any MCP connection**, to the roles that may use it), **Anyone**, **Signed-in users**, or **Holders of specific permissions**. You can only choose permissions you hold.
- **What it does**: **Reads data**, **Changes data**, **Reaches outside the site** (the default), **Deletes data** or **Changes security settings**. Tools that delete data or change security settings are never open to anyone.
- **Requires approval**: a person approves each call. It is always on for tools that reach outside the site, delete data or change security settings.

**Rules of single tools** lists the accepted tools and the tools that already have a rule of their own. Leave a tool on **Same as the connection** to use the rule above, or give it its own callers, permissions, kind or approval. For example, open one read-only search tool to signed-in users while the rest of the connection stays limited. A person a single tool's rule lets in is offered that tool alone.

Only someone who holds **Access the tools of any MCP connection** can let more people call the tools, say that a tool does less than before, or turn an approval off. Without it, such a change is refused when you save.

## Give an assistant the tools

<YouTube video="ai-mcp" title="Video of giving an assistant the tools of a connection" start={234} end={267} />

A connection does nothing until an assistant uses it:

1. Open **Artificial intelligence** → **Profiles** and edit the profile.
2. On the **Capabilities** tab, tick the connection under **MCP connections**.
3. Click **Save**.

Only someone with the **Manage MCP connections** permission can add a connection to a profile or remove one; for anyone else the save is refused.

The assistant now sees the accepted tools of that server that the person chatting may use, and decides by itself when to call them. Profile templates and chat interactions have the same list (in a chat interaction it is called **Connections**).

:::caution[Tools really act]
A tool can change things on the other system. Give a connection only to the assistants that should be able to use it, and check what the server's tools do first.
:::

## Share your tools with other AI apps

<YouTube video="ai-mcp" title="Video of the MCP Server settings" start={267} end={324} />

With the **Model Context Protocol (MCP) Server** feature on, apps outside the site can use the tools you choose:

1. Open **Settings** → **Artificial intelligence** and find the **MCP server** section.
2. Choose the **Authentication type**: **OpenID Connect**, **API key** or **None (Anonymous access)**. Use **None** only for testing.
3. With **API key**, enter the key that apps must send (at least 32 characters), or click **Generate** to create one. Copy it first: the site keeps only a fingerprint of the key (a hash), so it can't show it again. To change it, enter a new key. With **OpenID Connect**, tick **Require access permission** to also ask for the **Access the MCP Server** permission.
4. Under **Tools** (and **Tool instances**, when that feature is on), tick what to share, or use **Select all tools**. Nothing is shared until you pick it.
5. Click **Save**. The site reloads its settings.

Some tools need a permission, such as **Manage file sources**. An app that signs in with **OpenID Connect** has the roles of the user or the application it signs in as, and can use the tools those roles allow. An app that uses **None** is a visitor, and so is an app that uses the **API key** unless **The settings key acts as** on the **Authentication** card names a role: it then can use the tools that role allows, but never tools that change security settings. Do not give the permission to the **Anonymous** or the **Authenticated** role for this: that opens the admin pages behind it to everyone who has the role. Create a role with only the permissions the app's tools need, and pick it as the role the settings key acts as.

**Expose all tools except destructive and security ones** shares every tool and tool instance except the ones that delete data or change security settings, and ignores your selection. Use it only when you trust every app that connects. You need the **Manage the MCP Server settings** permission, and to change this switch also **Access any AI tool**.

A tool or tool instance that needs an approval is never shared, and the lists don't show it, because nobody can approve an outside app's call. A shared tool instance is offered only to apps whose user or roles its **Who may use it** card allows. How outside apps connect is described in the [Technical Manual](../../ai/mcp/server.md).

## Share prompts

<YouTube video="ai-mcp" title="Video of adding an MCP prompt" start={324} end={379} />

A **prompt** is a ready-made instruction that other AI apps can offer to their users, with blanks to fill in.

1. Open **Artificial intelligence** → **Model context protocol** → **Prompts** and click **Add prompt**.
2. Enter a **Title**, a unique **Name** (other apps ask for the prompt by it), and a **Description** that says what it does.
3. Under **Arguments**, click **Add argument** for each blank. Give it a **Name**, and optionally a **Title** and **Description**, and tick **Required** when the app must supply it.
4. Under **Messages**, click **Add message**. Choose a **Role**, **User** or **Assistant**, and write the **Content**. An argument's name in double curly braces is replaced by the value the app supplies.
5. Click **Save**.

## Share resources

A **resource** is a file or other data that an app can read. With a resource, the app asks your site for the file when it needs it, so it always reads the current version instead of a pasted copy.

<YouTube video="ai-mcp-resources" title="Video overview of MCP resources" />

The video shows what resources are, the types below, and how to add a File, a Media, an SFTP and an FTP resource.

### The resource types

<YouTube video="ai-mcp-resources" title="Video of the resource types" start={57} end={99} />

Open **Artificial intelligence** → **Model context protocol** → **Resources** and click **Add resource**. **Available resource types** lists:

- **File** shares files from the site's `App_Data/Sites/{tenant}/McpFiles` folder. Ask whoever runs the server to put the files there.
- **Media** shares files of the media library.
- **Content item** shares one item of the site's content, and **Content type** [lists the items of a type](#share-a-list-of-content-items), such as every article.
- **FTP/FTPS** and **SFTP** read from a file server. They are available when the FTP or SFTP resource feature is on.
- **Recipe**, **Recipe schema** and **Recipe step schema** share the site's recipes with developer tools. You do not need them for everyday documents.

### Share a file

<YouTube video="ai-mcp-resources" title="Video of adding a File resource" start={99} end={142} />

1. Click **Add** on **File**.
2. Enter a **Display text** (the name in the list) and a **Name** (how apps identify the resource).
3. Add a **Description** that says what the file holds. AI apps read it to decide whether the resource is useful.
4. Leave the **MIME type**, which tells the app what kind of content it is, on `text/plain` or change it to match the file.
5. Enter the **Path**. The **Full URI** line under the field shows the address an app uses. A placeholder in curly braces, such as `{fileName}`, turns one resource into many: the app fills in the file it wants.
6. Click **Save**. The resource is listed with its type.

### Share media

<YouTube video="ai-mcp-resources" title="Video of adding a Media resource" start={142} end={172} />

Click **Add** on **Media** and fill in the same fields. In the **Path**, the placeholder `{path}` stands for the location of a file in the media library, so an app can ask for any file. To share a single file instead, replace the placeholder with its location. Click **Save**.

### Share a list of content items

Click **Add** on **Content type** and fill in the same fields. In the **Path**, enter `{contentType}`: the app fills in the type it wants, such as `Article`. The app gets only published items that it may view.

An answer lists 50 items at a time. When there are more, it also tells the app at which address to read the next page, so you do not have to set anything up. It does so on a page without an item that the app may view too, so an app that may view only some of the items still finds them. The placeholder `{page}` is for a path in which the app should always name the page, such as `{contentType}/{page}`. Adding it changes the address of the resource, so do not add it to a resource that apps already use.

### Share files from a file server

<YouTube video="ai-mcp-resources" title="Video of adding SFTP and FTP resources" start={172} end={234} />

1. Click **Add** on **SFTP**, then enter a **Display text**, a **Name** and a **Description**.
2. Enter the **Host**, the **Port** (22 by default), the **Host key fingerprint** and the **Username** of the file server. The fingerprint, such as `SHA256:...`, proves that the site reached the right server; your technical team or the server's owner gives it to you.
3. Sign in with a **Password**, or with a **Private key** and its **Passphrase**. Both are stored securely and never shown again. If you later change the host or port, enter them again, and the new server's fingerprint.
4. **Proxy Settings**, a **Connection timeout (seconds)** and a **Keep-alive interval (seconds)** are optional, and help with firewalls and slow networks.
5. Click **Save**.

An **FTP/FTPS** resource has the same **Host**, **Port**, **Username** and **Password**, plus an **Encryption mode** (**None (Plain FTP)**, **Explicit (STARTTLS)**, **Implicit (Port 990)** or **Auto detect**), a **Data connection type**, **Accept any certificate** and timeouts. Saving only stores the settings, so try each resource from an AI app before you rely on it.

## Use cases

- **Live facts.** Connect a time-zone, weather or ticket service so a support assistant answers from current information.
- **Company tools.** Give your assistants the tools your technical team already built, through one connection.
- **Other AI apps.** Let staff use their favorite AI app with the tools of your site.
- **Shared wording.** Publish the prompts every team should use, so everyone asks in the same way.

## Keep it safe

- Share only the tools you are comfortable having called. Prefer **API key** or **OpenID Connect** for the server, and keep **None** for testing.
- Start small: add one connection, give it to one assistant, and check the answers before you offer it more widely.
- Give the **Manage MCP ...** permissions only to the roles that need them.

## Related

- [Tools, agents and connections](tools-and-agents.md): built-in tools, tool instances, agents and A2A connections.
- [Profiles](profiles.md): the **Capabilities** tab.
- [Technical Manual: MCP](../../ai/mcp/index.md)
