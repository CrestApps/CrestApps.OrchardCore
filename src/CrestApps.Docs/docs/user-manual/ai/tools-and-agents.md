---
sidebar_label: Tools and Agents
title: Tools, Agents and Connections
description: Let an AI assistant take action with built-in tools and your own tool instances, call other AI agents, and connect to MCP and A2A services.
technical_manual:
  - ai/tool-instances
  - ai/tools
  - ai/agent
  - ai/mcp/client
  - ai/mcp/server
  - ai/mcp/webmcp
  - ai/a2a/client
---

Out of the box an assistant can only talk. **Tools** let it act: look up an order, search your documentation, list content items, send a notification. **Agents** are specialist assistants it can hand a job to. **Connections** bring in tools and agents from outside the site. You give an assistant any of these on the **Capabilities** tab of its [profile](profiles.md#capabilities-tab), and the AI decides by itself when to use them.

<YouTube video="ai-tools-and-tool-instances" title="Video overview of tools and tool instances" />

| | |
| --- | --- |
| **Menu** | **Artificial intelligence** → **Tool instances**; **Artificial intelligence** → **Model context protocol** → **MCP hosts**; **Artificial intelligence** → **Agent to agent hosts** |
| **Permission** | Manage AI tool instances; Manage MCP Connections; Manage Agent-to-Agent Connections; Access any AI tool, the permission a tool needs, or Access AI tool - *tool name*, to pick a tool; Access any AI agent, or Access AI agent - *agent name*, to use an agent |
| **Feature** | Orchard Core AI Agent (every built-in tool and agent, with the feature of its area), AI Tool Instances, Model Context Protocol (MCP) Client, Agent-to-Agent (A2A) Client |

<AskYourAdmin />

## Built-in tools

<YouTube video="ai-tools-and-tool-instances" title="Video of giving a profile its built-in tools" start={60} end={120} />

With the **Orchard Core AI Agent** feature on, the **Tools** section of the **Capabilities** tab lists actions the AI can take on this site, grouped by category. Some only appear when the matching site feature is on.

| Category | Examples |
| --- | --- |
| **Content Management** | Search, create, update, publish, unpublish, clone and delete content items |
| **Content definitions** | List and change content types and parts |
| **Features management** | List, search, enable and disable site features |
| **Users management** / **Roles management** | Search users, get user and role information |
| **Communications** | Send a user notification, send emails, send an SMS message |
| **Workflow management** | List and create workflows |
| **Recipes** | Apply site configuration and run recipes |
| **Tenants management** | Create, set up, enable, disable and remove tenants |
| **AI profiles** / **AI analytics** | List and view AI profiles; query chat analytics |
| **Media management** / **Search management** | List and move media files; list, rebuild and query search indexes |
| **Site settings** / **Features management** | Read and change settings; enable and disable features |
| **Design** / **Deployment** | Admin color schemes; deployment plans |
| **AI models** / **AI Tool Instances** | AI deployments, voices and pricing; tool instances |
| **System** | List time zones |
| **Time Tracker** | My time status, clock my time, list time entries, get time totals, save time entry and delete time entry: see [Time Tracker tools](../../ai/tools.md#time-tracker-tools) |

The list grows with the features on: a category only appears while its feature is on.

To give tools to a profile, open the profile's **Capabilities** tab, find tools with **Search tools...**, and tick them, or use **Select all tools** or **Select All in** *category*. Then **Save**.

:::caution[Choose tools with care]
Tools really act: a profile with **Delete content item** can delete content when someone asks it to. Give a public website assistant no tools that change anything, and give an admin assistant only the tools its users need.
:::

The full list of tools and what each does is in the [Technical Manual](../../ai/tools.md).

## Who can use tools

Who can use a tool depends on where it is ticked.

<YouTube video="ai-tools-and-tool-instances" title="Video of who can use a tool, and granting the permissions" start={120} end={200} />

- **On an AI profile** (and on the agents it calls), the profile decides which tools the assistant has, and each tool checks the person who is chatting. A tool needs the same permission as the page it works for: someone who may not manage orders can't list orders by asking. A few tools are for everyone, such as searching the knowledge base or booking an appointment. Visitors who are not signed in can use only those, and the ones for what every visitor may do on the site. A tool instance calls another system, which does not know who is chatting, so only tick the ones that are safe for everyone the profile serves.
- **In a chat interaction**, the person chooses the tools, so each one needs a permission. A person can only pick a tool when their role has the permission the tool needs, or **Access any AI tool**. A tool instance follows its own **Who may use it** card: left on its default, it needs its own permission, **Access AI tool - *tool name***, which the role list shows only while the card is left that way. A tool the person may not use is quietly left out, and the assistant answers without it. That often looks like a vague answer or "I can't do that".

When a chat interaction works for an administrator but not for someone else, check that person's role under **Access control** → **Roles**. **Access any AI tool** is a powerful permission and is given only to administrators by default; prefer granting the permissions the tools need. It lets a person pick every tool, but a tool still refuses someone who lacks its own permission.

## Tool instances

A tool instance is a tool that you set up yourself, from a ready-made kind, without code. For example, an *Order lookup* that calls your order system's web service, or a *Product docs search* that searches your public documentation site. Each instance becomes its own tool, and its **Who may use it** card says who may use it.

<YouTube video="ai-tools-and-tool-instances" title="Video of creating an HTTP API Request tool instance" start={200} end={290} />

### Create a tool instance

1. Open **Artificial intelligence** → **Tool instances** and click **Add tool instance**.
2. In **Available sources**, click **Add** on the kind of tool you need (see below).
3. Enter a **Name** and a **Description**, fill in the fields of that kind, and click **Save**.

| Field | What it does |
| --- | --- |
| **Name** | A unique name. The tool's function name, which the AI uses, is built from it, so it cannot be changed later. |
| **Description** | Tells the AI what this tool is for and when to use it. Be specific: "Looks up the status of a customer's order by order number". When several instances are of the same kind, the description is the only way the AI tells them apart. |

### Kinds of tool instances

<YouTube video="ai-tools-and-tool-instances" title="Video of the kinds of tool instances" start={307} end={368} />

| Kind | Use it to | Fields to fill in |
| --- | --- | --- |
| **HTTP API Request** | Call a web service, such as your order or booking system. | **Base URL**, **HTTP method**, **Timeout**, **Headers**, which values the AI may fill in (**Model provided values**), the **Parameters** card, which says exactly what the tool accepts (the AI or the conversation fills them in), and the **Authentication type** with its credentials. Your technical team provides these. |
| **Documentation search (sitemap)** | Search a public documentation site that has a sitemap, such as most help centers. | **Base URL** of the site, and optionally **Sitemap URL**, **Maximum results** and **Maximum pages**. |
| **Documentation search (search index)** | Search a documentation site that publishes a search index file. | **Base URL**, and optionally **Index URL** and **Maximum results**. |
| **Documentation search (Algolia DocSearch)** | Search a documentation site that uses Algolia search. | **Application ID**, **Search-only API key** and **Index name** from the site, and optionally **Maximum results**. |
| **Website search (live API)** | Search a site through its own search, such as a WordPress site. | **Base URL**. The other fields are already set for WordPress. |
| **Workflow** | Run one of your workflows when the AI calls the tool. Appears when the Workflows feature is on. | **Workflow**: a workflow that starts with the **AI Tool Called** event. |
| **Data source search (vector)** | Let the AI search one of your [data sources](knowledge.md#data-sources) only when it needs to. | **Data source**, **Retrieval mode**, **Strictness**, **Retrieved documents** and **Filter**. |

Secrets such as API keys and passwords are stored securely and never shown again. To keep a stored secret, leave its field blank when you edit the instance.

#### Parameters

Under **Parameters**, each parameter is one value the tool needs. **Filled by** says who provides it: **AI model provides**, **Fixed value** or **From context**. **Send as** says where the value goes: a **Path segment**, a **Request body field** or a **Query string parameter**. The AI cannot fill a request header, so **Request header** is not offered for a value the AI provides.

<YouTube video="ai-tool-instance-parameters" title="Video of where a parameter value goes" start={211} end={249} />

<YouTube video="ai-tool-instance-parameters" title="Video of checking and saving the parameters" start={249} end={286} />

:::note
A data source search tool cannot force the AI to answer only from your data. When answers must come from your content, attach the data source to the profile on its **Knowledge** tab and turn on **Restrict answers to retrieved data only** instead.
:::

### Use a tool instance

<YouTube video="ai-tools-and-tool-instances" title="Video of giving a tool instance to a profile" start={290} end={307} />

Tick the instance under **Tool instances** on the **Capabilities** tab of a profile, a profile template or a chat interaction, and save. In a chat interaction, people also need permission to use it (see [Who can use tools](#who-can-use-tools)).

## Agents

<YouTube video="ai-agents" title="Video overview of AI agents" />

The video creates an agent, lets an assistant use it, shows the agents that come with the site, sets who may use them and tries the agent on its own.

An agent is a profile of type **Agent**: a specialist with its own instructions and tools, such as a *Research Agent* or a *Writer Agent*. Another assistant can hand a job to it and use its answer. The **New AI profile** picker has ready-made agents to start from.

1. Open **Artificial intelligence** → **Profiles** and click **Add profile**. In the **New AI profile** window, click **Start** on **Blank profile**, give it a **Title**, choose **Profile type** **Agent**, and fill in its **Description**. Other assistants read the description to decide when to call the agent, so say exactly what it does.
2. Choose its **Availability**:
   - **On demand**: the agent is only included when it fits the user's request, and only for assistants that pick it.
   - **Always available**: the agent is included in every AI request, for every assistant on the site. This uses more tokens and costs more, and it gives every assistant the agent's tools; use it only for agents every assistant must be able to reach.
3. If the agent should act and not only answer, tick **Let this agent use its tools**, then tick its tools on its **Capabilities** tab. Without this box the agent runs without any tools when another assistant calls it, even if tools are ticked.
4. In the assistant that should call the agent, open the **Capabilities** tab, tick the agent under **Agents**, and save.

<YouTube video="ai-agents" title="Video of creating an agent and ticking it on an assistant" start={48} end={140} />

<YouTube video="ai-agents" title="Video of trying an agent with Invoke Profile" start={226} end={253} />

To try an agent on its own, use **Invoke profile** from its **Actions** menu (see [Chat with an AI assistant](chat.md#try-out-a-utility-or-agent-profile)).

### Agents that come with the site's features

<YouTube video="ai-agents" title="Video of the agents that come with the site's features" start={140} end={181} />

Each feature brings its own tools and agents. They are there only while the **Orchard Core AI Agent** feature and that feature are both on; for example, the content tools and the **Content agent** need Orchard Core AI Agent and Contents. Its agents are listed under **Agents** on the **Capabilities** tab of every AI profile, profile template and chat interaction. They start unticked, and an assistant only uses the ones you tick. Turn the feature off and its agents disappear. The **Office assistant** starting point makes an assistant with the agents for daily office work already ticked: see [Create a profile](profiles.md#create-a-profile).

Each of these agents looks after one part of the site and carries at most 20 tools, so it always sees all of them. An agent only has the tools whose features are on: for example, the **Content agent** gets the tools for widgets in a Flow or Bag only when Flows is on. You cannot change their instructions or tools; for an agent of your own, create an **Agent** profile as described above.

| Area | Agents |
| --- | --- |
| **Orchard Core** | Content (Contents), Content Type (Content Types), Site Structure (Menu, Taxonomies, Autoroute or Admin Menu), Media (Media), SEO (Sitemaps, robots.txt, URL rewriting or structured data), Search (indexes and queries), User Access (Users), Security (OpenID, Secrets, Rate Limits or shared links), Site Configuration (Features), Tenant (Tenants), Deployment (Recipes), Workflow (Workflows) and Admin Design (the admin color schemes) |
| **AI** | AI Profiles, AI Models, AI Integrations, AI Operations and AI Knowledge |
| **Commerce** | Catalog, Inventory, Orders, Fulfillment, Payments, Transactions, Invoicing, Subscriptions, Bookings, Marketing and Shop |
| **CRM and contact center** | CRM, Omnichannel Setup, Customer Service, Contact Center Setup, Contact Center Supervisor, Contact Center Workspace and Visitor Help |
| **Operations and workforce** | Calendar, Calendar Setup, Appointments, Work Orders, Dispatch, Field Service Setup, Workforce Scheduling, Workforce Requests, Time and Attendance, Workforce Planning and My Work |
| **People, data and platform** | Tenant Hierarchy, Parent Tenants, Staff, Payroll, Skills, Customer, Account, Reports, Report Builder, Data Connectors, Webhooks, Learning Tutor, Surveys and Admin Inbox |

The workforce agents are named on screen **Workforce scheduling agent**, **Workforce requests agent**, **Time and attendance agent** and **My work agent**. They show with **Workforce** and **Orchard Core AI Agent** on, and the timesheet and attendance tools of the Time and Attendance Agent only with **Workforce Time Clock**. This video gives an assistant the Time and Attendance Agent and asks it about timesheets:

<YouTube video="workforce-time-and-attendance-agent" title="Video of the Time and Attendance Agent answering questions about timesheets" start={131} end={193} />

The five **AI** agents each look after one part of the AI setup: **AI profiles** makes, changes and checks profiles, **AI models** works with deployments and their prices, **AI Integrations** adds MCP connections, **AI Operations** reads conversations and the chat figures, and **AI knowledge** works with data sources. **AI knowledge** needs a search service for the knowledge base index, such as Elasticsearch or Azure AI Search.

Two of the platform agents show only in one place: **Parent Tenants** only on the Default tenant, with Tenant Hierarchy Platform on, and **Tenant hierarchy** only inside a parent tenant, where its child tenants live.

For field service, the **Work orders**, **Dispatch** and **Field Service Setup** agents work in the admin chat: see [Work orders](../field-service/work-orders.md#ask-an-assistant) and [Dispatch](../field-service/dispatch.md#ask-an-assistant).

Each of these videos gives an assistant the agents of one area and asks them for real work in the admin chat:

- **Catalog**, **Inventory** and **Marketing**: ask about products, stock and coupons.

<YouTube video="ai-agents-catalog-inventory-and-marketing" title="Video of the Catalog, Inventory and Marketing agents" />

- **Orders**, **Payments**, **Fulfillment** and **Bookings**: ask about orders, shipments, refunds and bookings.

<YouTube video="ai-agents-orders-payments-and-fulfillment" title="Video of the Orders, Payments, Fulfillment and Bookings agents" />

- **Customer**, **Account**, **Invoicing**, **Transactions** and **Subscriptions**: ask about a customer, an account, invoices and balances.

<YouTube video="ai-agents-customers-accounts-and-billing" title="Video of the Customer, Account, Invoicing, Transactions and Subscriptions agents" />

- **Calendar**, **Calendar Setup** and **Visitor Help**: find a free time, book it, set up calendars and let visitors book. Customers' appointments now have the **Appointments** agent, so tick it next to **Calendar**.

<YouTube video="ai-agents-calendars-and-appointments" title="Video of the Calendar, Calendar Setup and Visitor Help agents" />

- **CRM**, **Omnichannel Setup** and **Customer Service**: work the day's activities, change the setup, answer tickets and the inbox.

<YouTube video="ai-agents-crm-and-customer-service" title="Video of the CRM, Omnichannel Setup and Customer Service agents" />

- **Contact Center Setup**, **Contact Center Supervisor** and **Contact Center Workspace**: set up queues, supervise the floor and ask about your own status.

<YouTube video="ai-agents-contact-center" title="Video of the Contact Center Setup, Supervisor and Workspace agents" />

- **AI profiles**, **AI models**, **AI Integrations**, **AI Operations** and **AI knowledge**: ask for a profile, check the deployments and prices, add an MCP connection and read the chat figures.

<YouTube video="ai-agents-ai-setup" title="Video of the AI agents that set up profiles, models, connections and reports" />

- **Content**, **Content type**, **Site Structure**, **Media**, **SEO** and **Search**: write and publish pages, add fields, change menus and the home page, tidy files, add redirects and search.

<YouTube video="ai-agents-content-and-media" title="Video of the Content, Content Type, Site Structure, Media, SEO and Search agents" />

- **User Access**, **Security**, **Site Configuration**, **Admin Design**, **Tenant**, **Deployment** and **Workflow**: ask about roles, rate limits, settings, colors, tenants, deployment plans and workflows.

<YouTube video="ai-agents-users-security-and-settings" title="Video of the User Access, Security, Site Configuration, Admin Design, Tenant, Deployment and Workflow agents" />

- **Data connectors**, **Webhooks**, **Parent Tenants** and **Admin Inbox**: connect outside data, check webhooks, see the tenants and search the admin and its audit trail.

<YouTube video="ai-agents-platform-and-data" title="Video of the Data Connectors, Webhooks, Parent Tenants and Admin Inbox agents" />

The profile templates **Content agent**, **Workflow agent**, **AI operations agent** and **Calendar agent** in the **New AI profile** picker still work, but the agents above replace them.

When you tick an agent on the **Capabilities** tab, the tools it already has leave the **Tools** list, and a note says how many are hidden. They are unticked, so they aren't saved as tools of their own: the agent brings them. Untick the agent and they show again, unticked. A tool you tick on its own, with no ticked agent that has it, works as before.

### Who can use agents

<YouTube video="ai-agents" title="Video of who can use an agent" start={181} end={226} />

Being allowed to chat with an assistant does not give a person its agents. Each agent's **Who may use it** card says who may use it. Left on its default, the agent needs its own permission, **Access AI agent - *agent name***, under **Access Control** → **Roles**; that permission is listed only while the card is left that way. **Access any AI agent** gives all of them.

- When someone chats, the assistant only offers the agents ticked on it that the person's role may use. A role that may only ask the assistant questions, for example about knowledge base articles, gets no agent until you grant its permission.
- Visitors who are not signed in get the agents allowed for the **Anonymous** role, such as **Visitor Help** or **Shop**. So do callers and texters who reach an assistant by phone or SMS: grant those agents to **Anonymous** too.
- On the **Capabilities** tab, people only see the agents they may use. An agent someone else ticked stays ticked when they save.
- A workflow or background task that runs an assistant has no person chatting, so it uses every agent ticked on the profile, but only the tools that are for everyone run.
- An agent set to **Always available** is not ticked anywhere, so it has no permission of its own and runs for everyone.

<YouTube video="ai-agents-ai-setup" title="Video of who may use the AI agents" start={381} end={415} />

The agent permission lets a person use the agent, and each tool inside it still checks the person. Someone with **View staff** but not **Manage staff** gets answers from the **Staff** agent, and a request to change a record is refused. So give a role the agent's permission and the permissions of the work it does. Give such a permission only to the roles that do that work, never to **Anonymous**.

**Access any AI agent** is a powerful permission and is given only to administrators by default; prefer granting the individual agents.

### Choose between tools and agents

For each part of the site, give an assistant either the tools or the agent, not both.

- **Tick the tools** when the assistant needs only a few of them, or does that kind of work in most conversations. It is faster and cheaper, because nothing is handed off.
- **Tick the agent** when the assistant does many kinds of work and the area needs many tools, such as content. The agent brings its own instructions for that area, and its tools only come into play when the job needs them.

If an assistant has both the **Content agent** and the content tools, it has two ways to do the same thing. It picks between them unpredictably, and you pay for both on every request.

## MCP connections

The Model Context Protocol (MCP) is a common way for AI apps to share tools. An MCP connection brings the tools of an outside MCP server, such as a time-zone service or your company's internal tools, into this site. Adding a connection, choosing how it signs in and giving it to an assistant are described in [Model Context Protocol (MCP)](mcp.md#connect-to-an-mcp-server).

<YouTube video="ai-mcp" title="Video of adding an MCP connection" start={96} end={151} />

## A2A connections

The Agent-to-Agent (A2A) protocol lets AI agents on different systems work together. An A2A connection lets your assistants call the agents of another system, and your site can offer its own **Agent** profiles to other systems. Creating agents, adding a connection and giving it to an assistant are described in [Agents and Agent-to-Agent (A2A)](a2a.md).

## Share your tools with other AI apps

With the **Model Context Protocol (MCP) Server** feature on, AI apps outside the site, such as a desktop AI assistant, can use selected tools of this site. You choose the **Authentication type** and tick the tools to share in the **Authentication** and **Exposed tools** cards of **Settings** → **Artificial intelligence**, and you can offer reusable prompts and files as well. See [Share your tools with other AI apps](mcp.md#share-your-tools-with-other-ai-apps), [Share prompts](mcp.md#share-prompts) and [Share resources](mcp.md#share-resources).

<YouTube video="ai-mcp" title="Video of the MCP Server section of the AI settings: the authentication type and the tools to share" start={267} end={324} />

1. Open **Settings** → **Artificial intelligence** and find the **Authentication** and **Exposed tools** cards.
2. Choose the **Authentication type** your technical team asks for: **OpenID Connect**, **API key** or **None (Anonymous access)**. Use **None** only for testing.
3. Tick the tools and tool instances to share under **Tools** and **Tool instances**. Nothing is shared until you pick it. **Expose all tools except destructive and security ones** shares every tool and tool instance except the ones that delete data or change security settings; use it only when you trust every app that connects. Only a user with **Access any AI tool** can change it. A tool that needs an approval is never shared and isn't in the lists, because nobody can approve an outside app's call.
4. Click **Save**. The site reloads its settings.

You need the **Manage the MCP Server settings** permission. How outside apps connect is described in the [Technical Manual](../../ai/mcp/server.md).

The server can also share reusable prompts and data with those apps. Manage them under **Artificial intelligence** → **Model context protocol** → **Prompts** (**Add prompt**: a **Title**, a **Name**, a **Description**, optional **Arguments**, and the **Messages** with their **Role** and **Content**) and **Resources** (**Add resource**, then a type (**File**, **Content item**, **Content type**, **Media**, **Recipe**, **Recipe schema** or **Recipe step schema**, and **FTP** or **SFTP** when their features are on), and a **Display text**, **Name**, **Path**, **Description** and **MIME type**). These menus appear only with the MCP Server feature on.
