---
title: AI Tools
description: Shared tool registration and orchestration concepts are documented in CrestApps.Core.
user_manual:
  - user-manual/ai/tools-and-agents
---

# AI Tools

The shared tool system is documented primarily in **CrestApps.Core**:

- [Tools](https://core.crestapps.com/docs/core/tools)
- [Agents](https://core.crestapps.com/docs/core/agents)
- [MCP](https://core.crestapps.com/docs/mcp/index)
- [A2A](https://core.crestapps.com/docs/a2a/index)

This page is the Orchard-specific catalog for the AI functions registered or documented in this repository. Shared framework utilities that are not registered by Orchard features in this repo, along with external MCP and A2A tools, continue to be documented in the shared Core docs.

Within Orchard Core, tools become useful through the modules that register or expose them:

- [AI Services](overview)
- [AI Agents](agent)
- [AI Documents](./documents/)
- [AI Data Sources](./data-sources/)
- [MCP](./mcp/)
- [A2A](./a2a/)

## Orchard-specific AI function catalog

Use this catalog to see which Orchard feature makes each AI function available and what it does. When the codebase adds, removes, renames, or re-describes an AI function, update this page together with the related feature docs so the catalog stays synchronized with the current registrations.

Tools marked as hidden in the shared Core registry are not shown in Orchard Core capability pickers such as AI Profile, AI Profile Template, Chat Interaction, workflow-task, or post-session tool selectors. Hidden tools are reserved for internal orchestration paths such as system agents that reference them explicitly by name.

This catalog only lists functions registered in code. Functions created by administrators from a tool instance source are not listed here because they are tenant data rather than code registrations. See [AI Tool Instances](tool-instances) for that surface.

### System tools

**Available when:** `CrestApps.OrchardCore.AI.Agent`

| Function | Description |
| --- | --- |
| `listTimeZones` | Retrieves a list of the available time zones in the system. |
| `listAIProfiles` | Lists AI profiles with optional filters for type, analytics, data extraction, and post-session processing. |
| `viewAIProfile` | Retrieves detailed configuration for a specific AI profile by ID or name. |
| `listAIConversations` | Lists AI conversations on every channel, newest first, by profile, status and time. |
| `viewAIConversation` | Reads a conversation's transcript, variables, extracted fields, analysis, evaluations and flow stages. |
| `getAIContactMemory` | Reads what the AI remembers about a contact. |

### AI quality tools

With the **AI Quality** feature on, the admin AI agent can also look at QA results and run tests, so an admin can ask questions such as "why did calls fail yesterday?" and get proposed fixes to review.

| Function | Description |
| --- | --- |
| `summarizeAIQuality` | Sums up QA evaluations over a period: count, average score, pass rate, resolution, sentiment, the most common issues, the questions asked most and the trend by day. |
| `listAITestCases` | Lists the simulation test cases. |
| `runAITests` | Queues test cases to run in the background and returns the batch. |
| `listAIAlerts` | Lists the alert rules and which are open. |

### Recipe tools

**Available when:** `CrestApps.OrchardCore.AI.Agent` + `OrchardCore.Recipes.Core`

| Function | Description |
| --- | --- |
| `applySiteSettings` | Applies predefined system configurations and settings using AI assistance. |
| `getOrchardCoreRecipeJsonSchema` | Returns the Orchard Core recipe root JSON Schema with a `steps` array. It can limit the schema to one step definition while still exposing every valid recipe step name. Call it first before building recipe JSON. |
| `listOrchardCoreRecipeStepsAndSchemas` | Lists all available Orchard Core recipe steps and returns their JSON schema definitions. |
| `importOrchardCoreRecipe` | Imports and runs Orchard Core recipes within your site. Call `getOrchardCoreRecipeJsonSchema` first and match that schema. |
| `listNonStartupRecipes` | Retrieves all available Orchard Core recipes that are not executed during startup. |
| `executeNonStartupRecipe` | Executes Orchard Core recipes that are not configured to run at application startup. |

### Tenant tools

**Available when:** `CrestApps.OrchardCore.AI.Agent` + `OrchardCore.Tenants`

| Function | Description |
| --- | --- |
| `listStartupRecipes` | Retrieves a list of Orchard Core recipes configured to run at application startup. |
| `createTenant` | Creates a new tenant in the Orchard Core application. |
| `getTenant` | Retrieves detailed information about a specific tenant. |
| `listTenant` | Returns information about all tenants in the system. |
| `enableTenant` | Enables a tenant that is currently disabled. |
| `disableTenant` | Disables a tenant that is currently active. |
| `removeTenant` | Removes an existing tenant that can be safely deleted. |
| `reloadTenant` | Reloads the configuration and state of an existing tenant. |
| `setupTenant` | Sets up new tenants. |

### Content tools

**Available when:** `CrestApps.OrchardCore.AI.Agent` + `OrchardCore.Contents`

| Function | Description |
| --- | --- |
| `searchForContentItems` | Searches for content items. |
| `getSampleContentItemForContentType` | Generates a structured sample content item for a specified content type. |
| `getContentItemSchema` | Returns the current content-item JSON schema for one or more Orchard Core content types. Call it immediately before `createOrUpdateContentItem` whenever that tool is available. |
| `publishContentItem` | Publishes a draft or previously unpublished content item. |
| `unpublishContentItem` | Unpublishes a currently published content item. |
| `getContentItemById` | Retrieves a specific content item by its ID or type. |
| `deleteContentItem` | Deletes a content item from the system. |
| `cloneContentItem` | Creates a duplicate of an existing content item. |
| `createOrUpdateContentItem` | Creates a new content item or updates an existing one. Before calling it, call `getContentItemSchema` first whenever available, then call it once for the top-level item and include nested or contained items in the same payload. |
| `getLinkForContentItem` | Retrieves a link for a content item. |

`getOrchardCoreRecipeJsonSchema` should be called immediately before `importOrchardCoreRecipe` whenever recipe-backed JSON needs to be generated. Its response always describes the root recipe object with a `steps` array; when you request a specific step, the schema still lists every valid step name in `steps[].name` but only expands the selected step's payload contract. If you ask for an unknown step, the tool returns an error that includes the available step names so the request can be retried with a valid identifier.

When `createOrUpdateContentItem` is available alongside recipe-backed content schema support, call `getContentItemSchema` immediately before it and request the parent content type plus any nested content types that will appear in the payload so the model can inspect the current content-item contract.

`createOrUpdateContentItem` must be called for the parent content item only. When the payload contains nested or contained content items such as `BagPart`, `FlowPart`, widgets, or blocks, include those child items inside the parent JSON instead of invoking the tool once per child item. During creation, the tool now initializes each nested content item with Orchard Core's `NewAsync()` flow before merging the authored payload, so nested handlers run for child items too. The tool also rejects payloads when the submitted JSON does not match the expected Orchard Core content-item shape. By default it uses dropped-value detection after `ContentItem` mapping to catch misplaced or unmapped values. If `CrestApps.OrchardCore.Recipes` is enabled, the tool validates the payload against the content type's recipe-backed JSON schema as authored, uses the registered contained-part schema metadata to find nested child payloads recursively, and returns the same schema contract in its corrective guidance so the model can retry with the correct structure.

### Content definition tools

**Available when:** `CrestApps.OrchardCore.AI.Agent` + `OrchardCore.ContentTypes`

| Function | Description |
| --- | --- |
| `getContentTypeDefinition` | Retrieves the definitions of all available content types. |
| `getContentPartDefinition` | Retrieves the definitions of all available content parts. |
| `listContentTypesDefinitions` | Provides a list of available content type definitions. |
| `listContentPartsDefinitions` | Provides a list of available content part definitions. |
| `listContentFieldDefinitions` | Provides a list of available content fields. |

### Content definition recipe tools

**Available when:** `CrestApps.OrchardCore.AI.Agent` + `OrchardCore.ContentTypes` + `OrchardCore.Recipes.Core`

| Function | Description |
| --- | --- |
| `removeContentTypeDefinition` | Removes the content type definition. |
| `removeContentPartDefinition` | Removes the content part definition. |
| `applyContentTypeDefinitionFromRecipe` | Creates a new content type definition or updates an existing one. |

`applyContentTypeDefinitionFromRecipe` needs **Edit content types** and `createOrUpdateWorkflow` needs **Manage workflows**, not **Manage recipes**, so each imports only its own recipe steps (`ContentDefinition` and `ReplaceContentDefinition`, or `WorkflowType`) and refuses a recipe with a script or file directive such as `[js: ...]` or `[file: ...]` in any value. Orchard Core evaluates those directives before a step runs, and they can read the site's configuration or change content. Use `importOrchardCoreRecipe`, which needs **Manage recipes**, for a recipe that needs them.

### Feature management tools

**Available when:** `CrestApps.OrchardCore.AI.Agent` + `OrchardCore.Features`

| Function | Description |
| --- | --- |
| `disableSiteFeature` | Disables site features. |
| `enableSiteFeature` | Enables site features. |
| `searchSiteFeature` | Searches available features for a match. |
| `listSiteFeature` | Retrieves available site features. |
| `getSiteFeature` | Retrieves info about a feature. |

### Communication tools

**Available when:** `CrestApps.OrchardCore.AI.Agent` + one or more communication features

| Function | Required feature | Description |
| --- | --- | --- |
| `sendNotification` | `OrchardCore.Notifications` | Sends a notification message to a user. |
| `sendEmail` | `OrchardCore.Email` | Sends an email message on behalf of the logged-in user. |
| `sendSmsMessage` | `OrchardCore.Sms` | Sends an SMS message to a user. |

### User and role tools

**Available when:** `CrestApps.OrchardCore.AI.Agent` + the matching user-management feature

| Function | Required feature | Description |
| --- | --- | --- |
| `getUserInfo` | `OrchardCore.Users` | Gets information about a user. |
| `searchForUsers` | `OrchardCore.Users` | Searches the system for users. |
| `getRoleInfo` | `OrchardCore.Roles` | Gets information about a role. |

### Workflow tools

**Available when:** `CrestApps.OrchardCore.AI.Agent` + the matching workflow feature set

| Function | Required feature(s) | Description |
| --- | --- | --- |
| `getWorkflowType` | `OrchardCore.Workflows` | Gets information about a workflow type. |
| `listWorkflowTypes` | `OrchardCore.Workflows` | Lists information about workflow types. |
| `createOrUpdateWorkflow` | `OrchardCore.Workflows` + `OrchardCore.Recipes.Core` | Creates or updates a workflow. |
| `listWorkflowActivities` | `OrchardCore.Workflows` + `OrchardCore.Recipes.Core` | Lists all available tasks and activities for workflows. |

### Analytics tools

**Available when:** `CrestApps.OrchardCore.AI.Agent` + `CrestApps.OrchardCore.AI.Chat.Analytics`

| Function | Description |
| --- | --- |
| `queryChatSessionMetrics` | Queries aggregated chat session analytics metrics with optional date range and profile filters, returning statistics for charts and reports. |

### Memory tools

**Available when:** `CrestApps.OrchardCore.AI.Memory` is enabled and user memory is enabled for the current authenticated user

| Function | Description |
| --- | --- |
| Search User Memories | Semantic search across the current user's saved memories. |
| List User Memories | Enumerates the current user's existing memories. |
| Save User Memory | Creates or updates a named memory entry for the current user. |
| Remove User Memory | Removes a saved memory entry when it should be forgotten. |

### NLWeb tools

**Available when:** `CrestApps.OrchardCore.NLWeb` with `CrestApps.OrchardCore.AI` on

The tool answers as the caller, with the **Ask the site questions with NLWeb** (`QueryNLWeb`) permission, and only returns published content items the caller may view. See [NLWeb](../modules/nlweb.md#the-ask-tool).

| Function | Description |
| --- | --- |
| `ask` | Asks the site a question in natural language (NLWeb) and returns the matching content items as schema.org objects, with a summary or an answer written from them when asked. Selectable on the MCP Server, WebMCP and AI profiles. |

### Search Engine Optimization tools

**Available when:** `CrestApps.OrchardCore.Seo` with `CrestApps.OrchardCore.AI` on

The tools set up schema.org structured data. Changing a content type needs **Edit content types**, and changing the site settings needs **Manage the advanced SEO settings**. See [Advanced SEO](../modules/advanced-seo.md#ai-tools).

| Function | Description |
| --- | --- |
| `getSchemaOrgOptions` | Lists the content types with their schema.org type and the types the editor knows; for a content type, its settings, the values its items can give, a type's properties and the suggested mappings. |
| `configureContentTypeSchemaOrg` | Adds the Schema.org part to a content type if needed, sets its schema.org type and maps its properties, adding the suggested mappings unless told not to. Returns the required properties still missing. |
| `configureSiteStructuredData` | Reads or changes the site's publisher, logo and profiles, and whether pages describe the web site and its search. |

### Calendar tools

**Available when:** `CrestApps.OrchardCore.Calendars` with `CrestApps.OrchardCore.AI` on

These tools act for the signed-in person using the AI, with that person's access to each calendar, and refuse anonymous callers and callers without **Use calendars** (`AccessCalendars`). See [Calendars](../modules/calendars.md#ai-tools).

| Function | Description |
| --- | --- |
| `listCalendars` | Lists the calendars the user can see. |
| `findCalendarEvents` | Lists the events on the user's calendars between two times (at most 62 days apart). |
| `findFreeTime` | Finds times when the user and others are free, optionally together with calendars such as a room (at most 31 days). |
| `createCalendarEvent` | Adds an event to one of the user's calendars, or to their personal calendar when none is named. |
| `moveCalendarEvent` | Moves an event, or one occurrence of a repeating event, to another time. |
| `cancelCalendarEvent` | Cancels an event, or one occurrence of a repeating event. |

### Learning tools

**Available when:** `CrestApps.OrchardCore.Learning.AI` on (`explainMyQuizResult` also needs `CrestApps.OrchardCore.Learning.Assessments`)

These tools act for the signed-in person using the AI and refuse anonymous callers. The learner tools need **Access learning** and read only the person's own enrollments and attempts; the staff tools list only learners in the person's scope (everyone with **View learner records**, the learners of the courses the person teaches, or the people the person manages). See [Learning AI](../modules/learning-ai.md#learning-ai-tools).

| Function | Description |
| --- | --- |
| `getMyLearningProgress` | Lists the learner's courses with their status, progress, due date, access end and course grade. |
| `getMyNextLesson` | Finds the next lesson the learner has not completed and may open now, with its link. |
| `explainMyQuizResult` | Gets the learner's quiz result: the score when the quiz shows it, and the questions, answers, right answers and feedback only when the quiz's review policy allows. |
| `listOverdueLearners` | Lists the learners whose course is past its due date, within the caller's scope. |
| `listLearnersExpiringSoon` | Lists the learners whose access to a course ends within the coming days, within the caller's scope. |

### Survey tools

**Available when:** `CrestApps.OrchardCore.Surveys.AI` on

These tools act for the signed-in person using the AI and refuse anonymous callers. Each checks the person's access to every survey it reads or writes: managing a survey, or reading its responses, through the Surveys permissions and the providers that grant access to surveys owned by other features.

| Function | Description |
| --- | --- |
| `list_surveys` | Lists the surveys, polls and quizzes the person manages or may read the results of, with their status, published version and number of responses. |
| `get_survey_results` | Gets the results of a survey's published version through each question type's analyzer: counts per choice, number statistics and a few written answers. Anonymous surveys with fewer responses than their minimum group size show no results. |
| `create_survey_draft` | Drafts a new survey from instructions or a document, checks it against the survey definition JSON schema and saves it as a draft for the person to review. It never publishes. Needs **Manage own surveys**. |

### Scheduling tools

**Available when:** `CrestApps.OrchardCore.Scheduling` with `CrestApps.OrchardCore.AI` on

These tools are meant for customer-facing assistants and also work for anonymous visitors. They offer only appointment types that are enabled and allow self-service, unless the caller has **Manage appointments**, and hold customers to the appointment type's booking policies. See [Scheduling](../modules/scheduling.md#ai-tools).

| Function | Description |
| --- | --- |
| `listAppointmentTypes` | Lists the kinds of appointments that can be booked. |
| `findAppointmentSlots` | Finds open times for an appointment. |
| `bookAppointment` | Books an appointment for the customer at a time `findAppointmentSlots` returned, and says which staff, rooms and equipment it is with. |
| `changeAppointment` | Cancels or moves a customer's appointment. The customer proves it is theirs with the manage code, or the email or phone number on the appointment. |

### Ticket tools

**Available when:** `CrestApps.OrchardCore.Tickets` with `CrestApps.OrchardCore.AI` on

These tools act for the signed-in person using the AI, within the tickets they may view and the actions their ticket permissions allow, and refuse anonymous callers. They are in the **Tickets** category and selectable on AI profiles. See [Tickets](../modules/tickets/ai.md#ai-tools).

| Function | Description |
| --- | --- |
| `listTicketOptions` | Lists the desks the user may open tickets in, every status with its category, the priorities and the ticket categories, with the ids the other ticket tools take. |
| `searchTickets` | Finds the tickets the user may view by number or subject words, status category, desk and assignee (`take` up to 25). |
| `getTicket` | Reads a ticket by id or number with its latest 20 replies, internal notes and events. |
| `createTicket` | Opens a ticket on a desk the user may reply in, for a requester named by name and e-mail, with a category from `listTicketOptions`. |
| `addTicketReply` | Sends a public reply (e-mailed to the requester) or adds an internal note, and can set a status with a reply. |
| `updateTicket` | Changes a ticket's status, priority or category (edit permission) or its team or assignee (assign permission). |

### Commerce tools

**Available when:** `CrestApps.OrchardCore.AgenticCommerce` with `CrestApps.OrchardCore.AI`, `CrestApps.OrchardCore.Products.Listing` and `CrestApps.OrchardCore.Products.Feeds` on

These tools are meant for a customer-facing shopping assistant and also work for anonymous visitors. They read the same products as the store's product feeds, and only products agents may see (**Show to AI agents**). The assistant never pays: `startStoreCheckout` returns a link where the buyer enters their address and pays in the store's own checkout. A signed-in visitor's checkout is theirs. The cart tools only use the caller's own cart. The tools are in the **Commerce** category and selectable on AI profiles, the MCP Server and WebMCP. They are marked safe for anyone, so WebMCP can offer them to visitors who aren't signed in (see [storefront tools](mcp/webmcp.md#storefront-tools)). See [Agentic Commerce](../modules/agentic-commerce.md#ai-tools).

| Function | Description |
| --- | --- |
| `searchStoreProducts` | Searches the store's products (`query`, `limit` 1 to 20, 10 by default). Returns each product with its variants, the item id to buy each with, its price and whether it is in stock. |
| `getStoreProduct` | Returns one of the store's products with its description, photos and variants, each with its item id, price and availability. Takes a product id or a variant's item id. |
| `startStoreCheckout` | Starts a checkout for the buyer's chosen items (item ids and quantities) and optional e-mail address, and returns its total, its items, any problems and the `checkout_url` where the buyer pays. |
| `addToStoreCart` | Adds an item (item id and quantity) to the caller's own cart and returns the cart. |
| `getStoreCart` | Returns the caller's own cart: its items, prices, subtotal and the cart page link. |

## Tool permissions

Tool permissions decide who may **attach** a tool, and, for chat interactions, who may **use** it. They do not limit who may use the tools of an AI profile: for a profile, the profile itself is the authorization boundary.

| Permission | Description |
| --- | --- |
| `QueryAnyAIProfile` (or `QueryAIProfile_{profileName}`) | Allows the identity to query the AI profile, and with it to use every tool the profile is configured with. |
| `AccessAnyAITool` | Allows the identity to use every registered AI function. This permission is security critical and is granted only to the `Administrator` role by default. |
| `AccessAITool_{toolName}` | Allows the identity to use one specific AI function. |

The tool permissions are checked in two places:

- **When tools are selected.** The tools editors of AI profiles, AI profile templates, chat interactions and the MCP server settings list only the tools the editing user holds `AccessAnyAITool` or `AccessAITool_{toolName}` for.
- **When a chat interaction sends a message.** The tools selected on the interaction are checked again against the person chatting. A tool they are not authorized for is excluded from the request instead of failing it. The model then answers without that capability, which usually looks like an incomplete or degraded answer. Each excluded tool is reported in the logs with a `Warning` entry that lists the tool names and the permissions to grant, so check the application log first when an interaction behaves correctly for an administrator but not for another user.

AI profile chats run the profile exactly as it is configured. This covers the admin chat, the frontend chat widget, and API or OpenID clients that query a profile. Anyone allowed to query the profile can use all of its tools, without holding any tool permission. That includes anonymous visitors when the `Anonymous` role has `QueryAIProfile_{profileName}`. The AI agent tools are the exception: each checks its own permission against the caller, as described in [AI agent tools check the caller](#ai-agent-tools-check-the-caller).

:::warning[Choose a profile's tools for its least-privileged user]
Do not attach tools that change data or site configuration, such as tools that create or edit content, enable features, manage tenants, run recipes, change settings, or send email or SMS, to a profile that less-privileged or anonymous users can query. Remember that text the model reads, such as uploaded documents, crawled pages and content items, can steer it toward calling those tools.
:::

:::tip
Custom roles and OpenID applications that query a profile need only the profile query permission to use its tools. To use the tools of a chat interaction, a user needs `AccessAnyAITool`, or the matching `AccessAITool_{toolName}` permission for every tool the interaction uses.
:::

### AI agent tools check the caller

The tools of the **AI Agent** feature act on the site, so each one has a permission that the person driving the conversation must hold before it acts, whatever the profile allows. A caller who isn't signed in is refused, and so is a tool run with no caller at all, such as from post-session processing, a background task or a scheduled workflow. A refused tool answers the model with "You are not allowed to use this function." Only `listTimeZones` runs for anyone.

| Tools | Permission the caller needs |
| --- | --- |
| `listAIProfiles`, `viewAIProfile` | `ManageAIProfiles` |
| `listAIConversations`, `viewAIConversation`, `getAIContactMemory`, `summarizeAIQuality`, `listAITestCases`, `runAITests`, `listAIAlerts` | `ManageAIQuality` |
| `queryChatSessionMetrics` | `ViewChatAnalytics` |
| `applySiteSettings`, `getOrchardCoreRecipeJsonSchema`, `listOrchardCoreRecipeStepsAndSchemas`, `importOrchardCoreRecipe`, `listNonStartupRecipes`, `executeNonStartupRecipe` | `ManageRecipes` |
| The tenant tools, and `listStartupRecipes` | `ManageTenants` |
| `searchForContentItems` | `ListContent`, and only the items the caller may view are returned |
| `getContentItemById`, `getLinkForContentItem` | `ViewContent` on the item |
| `createOrUpdateContentItem` | `EditOwnContent`, then `EditContent` on the item, and `PublishContent` on it unless it stays a draft |
| `publishContentItem`, `unpublishContentItem` | `PublishOwnContent`, then `PublishContent` on the item |
| `deleteContentItem` | `DeleteOwnContent`, then `DeleteContent` on the item |
| `cloneContentItem` | `CloneOwnContent`, then `CloneContent` on the item |
| `getSampleContentItemForContentType`, `getContentItemSchema` and the content definition read tools | `ViewContentTypes` |
| `applyContentTypeDefinitionFromRecipe`, `removeContentTypeDefinition`, `removeContentPartDefinition` | `EditContentTypes` |
| The feature tools | `ManageFeatures` |
| `sendEmail`, `sendSmsMessage`, `sendNotification` | `AccessAITool_sendEmail`, `AccessAITool_sendSmsMessage` or `AccessAITool_sendNotification` (or `AccessAnyAITool`) |
| `getUserInfo` | `ViewUsers` |
| `searchForUsers` | `ListUsers`, and only the users the caller may list are returned, with their id, user name, email, roles and whether they are enabled |
| `getRoleInfo` | `ViewRoles` |
| The workflow tools | `ManageWorkflows` |

A check "on the item" is Orchard Core's own content check, so an author with only the "own" permissions acts on their own items, and content types with their own permissions are honored.

An AI profile doesn't save with an AI agent tool, run during the conversation or as a post-session tool, that someone who can query the profile may not use: visitors who aren't signed in when the `Anonymous` role can query it, people who chat through a browser API key that names the profile (they aren't signed in either), or any role that can query it without the tool's permission. The rule applies everywhere a profile is saved: the profile editor, the profiles API, the `AIProfile` and `CreateAIProfileFromTemplate` recipe steps (an update is checked before anything is written), the profile wizard and builder, and restoring a version. A browser API key can't name a profile that has such a tool either. Grant the role the permission, remove the tool, or stop the role from querying the profile. Granting a role access to a profile later doesn't run this check, but the tool still refuses a caller without its permission.

The tools editor of the **AI Completion using Direct Config** workflow task offers, and saves, only the tools the person editing the workflow may use, as the profile editor does; tools already on the task that they can't use are kept.

A module registers the permission for its own tool with `services.RequireAIToolPermission(toolName, permission)` from `CrestApps.OrchardCore.AI.Core.Extensions`, and checks it at the start of the tool with `AIToolCallerAuthorization.IsAuthorizedForToolAsync(arguments.Services, Name)`.

### How the caller is resolved

The caller, for both the chat interaction check and the AI agent tools' own checks, comes from the framework's `IUserAccessor` rather than from `IHttpContextAccessor`. This matters for SignalR: `HttpContext` is frequently unavailable inside hub invocations on long-lived transports, on backplane-delivered messages, and behind hosted SignalR services, so resolving the caller from the HTTP request could not be relied upon there. The AI chat and chat interaction hubs publish the connection's principal for the duration of every invocation, which means tool permissions are evaluated the same way over SignalR as they are over a regular HTTP request.

When there is no caller, or the caller isn't signed in, the two checks differ:

- **The chat interaction check** (which tools a chat interaction may send) is skipped when there is no caller at all, such as a background task, a workflow or a recipe, so the configured tools are sent. For an unauthenticated caller it still runs, so whatever you grant the `Anonymous` role applies exactly as it does elsewhere in Orchard Core.
- **The AI agent tools' own check** refuses both: a tool run with no caller (post-session processing, a background task, a scheduled workflow) and a caller who isn't signed in, including a browser API key, are refused, whatever the profile or interaction allows. See [AI agent tools check the caller](#ai-agent-tools-check-the-caller). Tools of other modules follow their own rules, described with each tool.

An anonymous visitor using a public chat widget is querying an AI profile, so the profile's query permission decides which of its tools are offered; an AI agent tool among them still refuses the visitor.

## Invocation Context (AIInvocationScope)

`AIInvocationScope` is the shared per-request context for references, tool state, and other invocation-scoped data. For the framework-level explanation, see the shared Core documentation:

- [Tools](https://core.crestapps.com/docs/core/tools)
