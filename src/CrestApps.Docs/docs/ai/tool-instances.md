---
title: AI Tool Instances
description: Configure reusable AI tool instances from registered sources and expose each one to the AI model as its own function.
user_manual:
  - user-manual/ai/tools-and-agents
---

# AI Tool Instances

An **AI tool instance** is a user-configured tool built from a developer-registered *tool instance source*. A source describes the shape of a capability once (for example, "call an HTTP API"), and administrators then create as many named instances of that source as they need. Each instance is exposed to the AI model as its own function, with its own name, description, permission, and settings.

This is the difference between a tool and a tool instance:

| Concept | Registered by | Cardinality | Example |
| --- | --- | --- | --- |
| Tool | Developer, in code | One function per tool | `search_content_items` |
| Tool instance source | Developer, in code | Blueprint only, never callable directly | `http-api-request` |
| Tool instance | Administrator, in the admin UI | Many per source, one function each | `Order Lookup API`, `Shipping Rates API` |

<YouTube video="ai-tool-instance-parameters" title="Video overview of the parameters of a tool instance" />

## Enabling the feature

Enable the **AI Tool Instances** feature (`CrestApps.OrchardCore.AI.ToolInstances`). It depends on the **AI Services** feature and adds the **Artificial Intelligence** → **Tool instances** admin menu entry.

## Managing tool instances

**Artificial intelligence** → **Tool instances** lists the instances. **Add tool instance** opens a modal of every registered source; the editor then renders the shared **Name** and **Description** fields first, followed by the fields the source contributes. Creating instances in the admin, with a screencast, is described in the User Manual under [Tool instances](../user-manual/ai/tools-and-agents.md#tool-instances).

The **Name** must be unique across all tool instances and cannot be changed after the instance is created, because it is used to derive the function name that the AI model calls. Function names are prefixed and sanitized automatically, so `Order Lookup API` becomes something like `tool_instance_order_lookup_api`.

The **Description** matters more than it looks. When several instances share the same source, the description is the only thing the AI model uses to decide which instance to call, so describe the concrete purpose of the instance rather than the source it was built from.

## The HTTP API request source

The feature always registers the built-in `http-api-request` source, so a usable source is available out of the box. It issues an HTTP request to a configured endpoint and returns the response to the AI model. It captures:

- **Base URL** — the absolute HTTP or HTTPS URL the request targets.
- **HTTP method** — `GET`, `POST`, `PUT`, `PATCH`, or `DELETE`.
- **Timeout** — the per-request timeout in seconds. Leave empty to use the default.
- **Headers** — static headers always added to the request, expressed as a JSON object such as `{ "Accept": "application/json" }`.
- **Model provided values** — whether the AI model may supply a relative path, query string parameters, or a request body. Disable anything the instance should not expose.
- **Authentication type** — `None`, `API Key`, `Bearer Token`, `Basic`, or `OAuth 2.0`. The credential fields shown below the selector change to match the selected type.

All secrets (API key, token, password, and client secret) are encrypted with ASP.NET Core data protection before they are stored. When you edit an existing instance, leaving a secret field empty keeps the previously stored value.

The base URL and the OAuth 2.0 token endpoint may not be on the site's own network (loopback, private, link-local, the cloud metadata services), in the editor, in the `AIToolInstances` recipe step and when a host name resolves to such an address. The request is sent through the AI egress guard, which checks every address it connects to, redirects included. A host that runs internal APIs on purpose sets `CrestApps:AI:Egress:AllowPrivateNetwork` to `true`; the cloud metadata services stay refused.

The check resolves the host name when the instance is saved, and the same rule applies to AI connections, deployments and data sources. An Azure OpenAI, Azure AI Search or other provider endpoint reached through a private endpoint resolves to a private address from inside the network, so it can be saved only when the host sets `CrestApps:AI:Egress:AllowPrivateNetwork`. A host name that doesn't resolve when it is saved is refused too, since it can't be checked, unless the host allows a private network (where a private resolver may answer it only later). The Azure AI Search and Elasticsearch data sources also check the address when they connect; so do the model provider clients (OpenAI, Azure OpenAI, Azure AI Inference, Ollama, Claude, Copilot), for the connections in the configuration files too. A model server on the site's own network, such as a local Ollama, therefore needs `CrestApps:AI:Egress:AllowPrivateNetwork`; in development, this machine is allowed.

A stored API key, password, token or client secret is only sent to the server it was entered for. Changing the scheme, host or port of the base URL, endpoint or token endpoint asks for it again; a change of path keeps it.

## The documentation search sources

The feature also registers four built-in sources that turn a public documentation site into a searchable tool instance, so the AI model can answer questions from product or framework documentation without indexing it into a vector store. Each configured instance binds one site and is exposed to the model as its own function, so you can offer "search the CrestApps docs" and "search the Orchard Core docs" as two distinct tools.

Pick the source that matches how the site publishes its content:

| Source | Best for | How it works |
| --- | --- | --- |
| **Documentation search (sitemap)** (`sitemap-documentation`) | Any site that publishes a `sitemap.xml`, such as Docusaurus, MkDocs, and most static sites. | Crawls pages, strips the HTML, and ranks passages locally with keyword scoring. |
| **Documentation search (search index)** (`search-index-documentation`) | MkDocs Material and other sites that publish a fetchable `search_index.json`. | Downloads the prebuilt index once and ranks its entries locally. |
| **Documentation search (Algolia DocSearch)** (`algolia-documentation`) | Docusaurus sites (and others) wired to hosted Algolia DocSearch. | Forwards the query to Algolia, which performs the ranking. |
| **Website search (live API)** (`website-search`) | WordPress sites and any site that exposes its own search API. | Calls the site's own search API live on each request — no crawling, no local corpus, and no cold-start indexing delay. The site performs the ranking. |

All four sources carry the **Knowledgebase** category. Each source captures its own fields:

- **Sitemap** — a **Base URL** (the site root, for example `https://example.com`), an optional **Sitemap URL** (defaults to `{BaseUrl}/sitemap.xml`), an optional **Maximum results**, and an optional **Maximum pages**.
- **Search index** — a **Base URL** (used to resolve relative links and the default index URL), an optional **Index URL** (defaults to `{BaseUrl}/search/search_index.json`), and an optional **Maximum results**.
- **Algolia** — an **Application ID**, a **search-only API key** (never a write key), an **Index name**, and an optional **Maximum results**. The API key is encrypted with ASP.NET Core data protection before it is stored; when you edit an existing instance, leaving the API key field empty keeps the previously stored key. Changing the application ID changes the server, so enter the key of the new application.
- **Website search** — a **Base URL** (the site root) plus overridable request and response-mapping fields, all defaulting to the WordPress REST search endpoint, so a WordPress site needs only a base URL. The **Search endpoint path** (`/wp-json/wp/v2/search`), **Query parameter** (`search`), and **Extra query parameters** (`_embed=1`) shape the request; the **Results array path**, **Title path** (`title`), **URL path** (`url`), and **Snippet path** (`_embedded.self[0].excerpt.rendered`) are dotted paths (supporting `[index]`) that map the JSON response to each result's title, URL, and text snippet. An optional **Maximum results** caps how many results a search returns.

The sitemap and search index sources materialize a corpus (the crawled pages or the downloaded index) on the first search and cache it; later searches reuse the cache until the instance settings change. The website search source keeps no corpus — it issues a live query per request — so there is no cold-start indexing delay and results reflect the site's own relevance ranking.

These instances are usable anywhere tool instances are — on a profile, a chat interaction, or exposed to external clients through the [MCP server](mcp/server.md#tool-exposure), or to AI agents in the browser through [WebMCP](mcp/webmcp.md), site-wide or on one content item's page.

## The data source search source

When the **AI Data Sources** feature is enabled, the tool instances feature also registers a **Data source search (vector)** source (`data-source-search`), also under the **Knowledgebase** category. It turns one of the [AI data sources](data-sources/index.md) you already curate into a callable vector search function, so the model can reach a knowledge base on demand instead of having it attached to a profile and retrieved on every turn.

Each instance binds **one** data source plus the retrieval parameters applied to every search it runs, so several instances can expose several knowledge bases side by side, each under its own function name and description. The instance captures:

- **Data source** — the knowledge base this tool searches. Required.
- **Retrieval mode** — *Chunk* returns only the matching chunks; *Hierarchical* returns the full source documents those chunks belong to, which gives the model complete context at a much larger payload.
- **Strictness** — how relevant a result must be to survive (1–5). Leave it empty to use the site default from **Settings** → **Artificial intelligence** → **Data sources**.
- **Retrieved documents** — the number of top-scoring results to return (3–20). Leave it empty to use the site default.
- **Filter** — an optional OData filter expression, validated as you save and translated to the index provider's own filter syntax before the search runs.

The model supplies only the search phrases — one, or up to three when a question spans genuinely distinct topics (*"how does our vacation policy compare with sick leave?"*). They are embedded in a single batched call with the **same embedding deployment the knowledge base index was indexed with**, searched in parallel, and fused into one ranking, so a passage matched by two phrases is returned once. Results carry `[doc:N]` citations, one per source document.

Leaving strictness and retrieved documents empty keeps reading the site defaults, so changing them under **Settings** moves every instance that did not pin its own value.

:::note
There is no **restrict answers to retrieved data only** option here, unlike the data source attached to a profile. Scope is enforceable on a profile because retrieval runs before the turn and shapes the prompt the model answers from. A tool the model chose to call cannot enforce it: the most it could do is word the "nothing found" reply differently, and the model stays free to answer from its general knowledge. Keep retrieval on the profile when answers must be grounded.
:::

:::tip
This source and the data source attached directly to an AI profile share one retrieval pipeline, so an instance honors exactly the same parameters, thresholds, and output format. The difference is where the parameters come from: the instance carries its own, and the model decides when to search rather than retrieval running on every turn.
:::

## Assigning instances to a profile

The **Tool instances** section of the **Capabilities** tab on an **AI Profile** (or an **AI Profile Template** of the *Profile* source) lists every instance the current user is allowed to access. Selected instances are stored in `AIToolInstanceMetadata` and passed to the AI model alongside the profile's regular tools.

Because AI profile templates copy their properties onto the profiles created from them, instances selected on a template are inherited by every profile created from that template.

## Assigning instances to a chat interaction

The **Capabilities** tab of a **Chat Interaction** has the same **Tool instances** section. Cloning an interaction (**Chat with Preset Settings**) carries the selected instances over to the copy.

See [Use a tool instance](../user-manual/ai/tools-and-agents.md#use-a-tool-instance) in the User Manual.

## Using instances during post-session processing

AI profiles and profile templates that use post-session processing can also invoke tool instances while analyzing a closed conversation. Open the **Data processing and metrics** tab, then open the post-session **Capabilities** tab, where tools and tool instances are selected together.

This selection is stored separately from the **Capabilities** selection, so an instance that a live conversation may call is not automatically available during post-session analysis, and vice versa. Selecting only tool instances is enough to run post-session processing through the tool-enabled path; no regular tools are required.

Post-session analysis never runs as the person who started it, whether that is the background close task, an API call, a workflow or a person's request, because its tools act on what a visitor wrote. It runs as a visitor, or as the role chosen under **Run post-session tasks as** (see [Running AI work as a role](tools.md#running-ai-work-as-a-role)).

## Who may use an instance

Each instance editor has a **Who may use it** card. Its rule is stored in the instance's `AIToolInstanceAccessMetadata` and checked right before every call, whichever profile, agent, MCP client or workflow makes it:

- **Who may call it**: holders of the instance's own permission (the default, `AccessAITool_{functionName}`, implied by **Access any AI tool**), anyone, signed-in users, or holders of specific permissions picked from the site's permissions. You can pick only permissions you hold, and a permission name the site doesn't know is refused. Opening an instance to more callers (signed-in users over a permission, anyone over signed-in users, or a permission it didn't name before), saying it does less than before, or turning its approval off also needs **Access any AI tool**. A new instance starts from its own permission, so without **Access any AI tool** you can save it only with that permission or narrower, and copying an instance whose rule names other permissions needs it too; the same goes for connections, agents, prompts and resources with their own "any" permission. A permission the **Anonymous** role holds, such as **View content** by default, lets every visitor in, so the editor treats it as anyone: moving to it from signed-in users counts as opening the record to more callers, and it can't be chosen where anyone isn't allowed (an instance that deletes data or changes security settings, or a source that keeps anyone out). The gate also never opens an instance that deletes data or changes security settings to a visitor through a permission. The editor checks the Anonymous role when the record is saved: a permission saved before stays when visitors are granted it later, and so does the instance's own permission if you grant that to **Anonymous**. Granting a role to visitors opens to them every instance of another kind that the role's permissions let in, so review the instances that use a permission before you grant it to **Anonymous**.
- **What it does**: reads data, changes data, reaches outside the site, deletes data or changes security settings. The card lists only the kinds at or above the floor of the instance's source and says what that floor is: an HTTP API request reaches outside the site, a workflow changes data at least, a documentation search reads data.
- **Requires approval**: a person approves each call. It is always on for instances that reach outside the site, delete data or change security settings.

The MCP server and WebMCP treat an instance like any other tool: their settings decide whether it is exposed (picked by name, or **Expose all tools except destructive and security ones**), and this rule decides which clients see and call it. An instance that requires approval is never exposed to their clients, and isn't listed in their pickers, because nobody can approve a call they make directly. HTTP API request instances reach outside the site, so they always require approval.

**Anyone** is shown only when the instance's source allows it (the documentation and data source searches do; HTTP API requests and workflows don't), and it is refused for instances that delete data or change security settings. The editor refuses what CrestApps.Core's catalog validation refuses, so a saved rule always passes it.

## Permissions

The feature adds two permissions:

| Permission | Description |
| --- | --- |
| `ManageAIToolInstances` | Create, edit, and delete the tool instances the user owns. |
| `ManageAIToolInstancesCreatedByOthers` | Also manage instances created by other users. Implies `ManageAIToolInstances`. |

Only `ManageAIToolInstances` is ever checked to decide whether the user may reach the management surface. The ownership check is applied afterwards, so a user who does not hold `ManageAIToolInstancesCreatedByOthers` may still manage their own instances.

In addition, an instance has its own permission, `AccessAITool_{functionName}`, implied by **Access any AI tool**. It is only the fallback of the instance's **Who may call it**: it is listed on the **Roles** page while the rule is left on **Holders of its own permission**, or is set to **Holders of specific permissions** but names none. When the rule names other permissions, or opens the instance to signed-in users or anyone, the instance's own permission isn't listed. **Access any AI tool** is always listed. A role that was granted the instance's permission keeps that grant stored, and it applies again if the rule is set back to its default.

Picking an instance follows the same rule. The **Tool instances** pickers of AI profiles, profile templates, chat interactions and the MCP server and WebMCP settings list an instance for a user its rule lets in (its own permission only as the fallback), and **Access any AI tool** can always pick every instance. The feature replaces the default tool instance registry with a permission-aware one, so an instance is only surfaced to the AI model when the current user is authorized for that instance.

## Importing and exporting

Tool instances can be moved between tenants with the standard Orchard Core deployment and recipe pipeline.

### Deployment plan

Enable **OrchardCore.Deployment** together with **AI tool instances**. The **AI tool instances** deployment step then becomes available when you build a deployment plan under **Tools** → **Deployments** → **Plans**. The step exports either every tool instance or only the instances you select. Each exported instance keeps its source, name, description, owner, and source-specific settings.

Secrets are never written to the export. During export, each source can remove its own sensitive data through an `IAIToolInstanceHandler`. The built-in sources use this to strip their credentials: the **HTTP API request** source clears the API key, bearer token, password, client secret, the values of its default headers and secret parameters, and any cached OAuth tokens, and the **Algolia** source clears the search-only API key. After importing on the target tenant, edit the instance and re-enter the required credentials.

A recipe that updates an existing **HTTP API request** or **Algolia** instance keeps its stored credentials and header values when it leaves them out or blank and the instance stays on the same server. A recipe that moves the instance to another server or Algolia application, or its credentials to another token endpoint, removes the ones it doesn't give again and logs a warning, and so does one that makes a password for a token endpoint a Basic password. The values of secret parameters follow the same rule. An instance that lost a credential is still imported, and works again once the credential is entered on its page. Give credentials in a recipe in clear text; they are stored protected. Text this site encrypted, such as from an export of an earlier version, is not accepted.

### Recipe step

The deployment step emits an `AIToolInstances` recipe step, which is also the step you author by hand in a recipe. On import, each entry is matched by `ItemId` first and then by `Name`; a matching instance is updated in place, otherwise a new instance is created from its `Source`. The source must be registered on the target tenant, so enable the feature that provides it before running the recipe.

```json
{
  "steps": [
    {
      "name": "AIToolInstances",
      "instances": [
        {
          "Source": "http-api-request",
          "Name": "Order Lookup API",
          "Description": "Looks up a customer's order status by order identifier.",
          "Properties": {
            "HttpApiRequestToolSettings": {
              "BaseUrl": "https://api.example.com/orders"
            },
            "AIToolInstanceAccessMetadata": {
              "Callers": "Permissions",
              "Permissions": ["ViewOrders"],
              "Kind": "External",
              "RequiresApproval": true
            }
          }
        }
      ]
    }
  ]
}
```

`AIToolInstanceAccessMetadata` carries the [Who may use it](#who-may-use-an-instance) card. `Callers` is `Default` (the instance's own permission), `Anyone`, `SignedInUsers` or `Permissions`; `Kind` is `Read`, `Write`, `External`, `Destructive` or `Security`. The step applies CrestApps.Core's catalog validation (the source's floor, no anyone for instances that delete data or change security settings), but not the editor's checks of the person saving: it accepts permission names the site doesn't know (they let nobody in) and permissions nobody running the recipe holds, and it may open an instance to more callers. Review recipes from others before you run them. An instance without it needs its own permission.

## Registering a custom source

A tool instance source is an `IAIToolInstanceSource` that turns an `AIToolInstance` into an `AITool`. Register it with `AddAIToolInstanceSource<TSource>` from your own feature's startup:

```csharp
using CrestApps.Core.AI.Tooling.Instances;

[RequireFeatures(AIConstants.Feature.ToolInstances)]
public sealed class MySourceStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddAIToolInstanceSource<WeatherToolInstanceSource>("weather", options =>
        {
            options.DisplayName = S["Weather Lookup"];
            options.Description = S["Looks up the forecast for a configured region."];
        });
    }
}
```

Register sources with `AddAIToolInstanceSource` rather than calling `AddToolInstances(...)` yourself. Source registration never decides registry policy, whereas `AddToolInstances` defaults to `useDefaultRegistry: true` and would add the built-in registry provider alongside the permission-aware one this feature installs, surfacing every instance to the model regardless of permissions.

To capture the fields your source needs, add a display driver for `AIToolInstance` and gate it on the source name:

```csharp
internal sealed class WeatherToolInstanceDisplayDriver : DisplayDriver<AIToolInstance>
{
    public override IDisplayResult Edit(AIToolInstance instance, BuildEditorContext context)
    {
        if (!string.Equals(instance.Source, "weather", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        return Initialize<WeatherToolInstanceViewModel>("WeatherToolInstance_Edit", model =>
        {
            var settings = instance.GetOrCreate<WeatherToolSettings>();

            model.Region = settings.Region;
        }).Location("Content:5");
    }

    public override async Task<IDisplayResult> UpdateAsync(AIToolInstance instance, UpdateEditorContext context)
    {
        if (!string.Equals(instance.Source, "weather", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        var model = new WeatherToolInstanceViewModel();

        await context.Updater.TryUpdateModelAsync(model, Prefix);

        instance.Put(new WeatherToolSettings
        {
            Region = model.Region,
        });

        return Edit(instance, context);
    }
}
```

Register the driver with `services.AddDisplayDriver<AIToolInstance, WeatherToolInstanceDisplayDriver>();`. Use `Content:1` for the shared name and description fields, and anything after it for source-specific fields, so the shared fields always render first.

### Removing secrets from exports

If your source stores credentials, add an `IAIToolInstanceHandler` so those secrets are removed from the deployment and recipe export. Gate the handler on your source name and clear the sensitive properties from `ExportData`:

```csharp
using CrestApps.OrchardCore.AI.Tools.Handlers;

internal sealed class WeatherToolInstanceExportHandler : IAIToolInstanceHandler
{
    public void Exporting(ExportingAIToolInstanceContext context)
    {
        if (!string.Equals(context.Instance.Source, "weather", StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        var settingsNode = context.ExportData["Properties"]?[nameof(WeatherToolSettings)]?.AsObject();

        if (settingsNode is null)
        {
            return;
        }

        settingsNode[nameof(WeatherToolSettings.ApiKey)] = string.Empty;
    }
}
```

Register it with `services.TryAddEnumerable(ServiceDescriptor.Transient<IAIToolInstanceHandler, WeatherToolInstanceExportHandler>());`. The built-in HTTP API request and Algolia sources ship with their own handlers, so their credentials are stripped automatically.

## Exposing the selector on your own model

`AIToolInstancesDisplayDriverBase<TModel>` (namespace `CrestApps.OrchardCore.AI.Core.Drivers` in the `CrestApps.OrchardCore.AI.Core` package) renders the instance picker for any `ExtensibleEntity`, filtering the list down to the instances the current user may access through `IAIToolInstanceAccessor` (`CrestApps.OrchardCore.AI.Core.Services`). Derive from it to add the selector to your own model; reference `CrestApps.OrchardCore.AI.Core`, never the AI module project:

```csharp
internal sealed class MyModelToolInstancesDisplayDriver : AIToolInstancesDisplayDriverBase<MyModel>
{
    public MyModelToolInstancesDisplayDriver(IAIToolInstanceAccessor instanceAccessor)
        : base(instanceAccessor)
    {
    }

    protected override string EditorLocation => "Content:7#Capabilities;9";
}
```

The following members are available for customization:

| Member | Purpose |
| --- | --- |
| `EditorShapeType` | The shape rendered for the picker. Defaults to `EditToolInstances_Edit`. Override it to match your editor's layout. |
| `EditorLocation` | Where the picker is placed. Defaults to `Content:7#Capabilities;9`. |
| `CanHandle(TModel)` | Skips the picker entirely for models it should not apply to. |
| `GetSelectedInstanceNames(TModel)` / `SetSelectedInstanceNames(TModel, string[])` | Where the selection is read from and written to. Defaults to `AIToolInstanceMetadata`, which the framework already honors when building the completion context. Override both when the selection belongs somewhere else. |

Register the driver from a startup class gated with `[RequireFeatures(AIConstants.Feature.ToolInstances)]` so it only appears when the feature is enabled.

## Related

- [AI Tools](tools.md)
- [AI Profiles](overview.md)
- [AI Profile Templates](profile-templates.md)
