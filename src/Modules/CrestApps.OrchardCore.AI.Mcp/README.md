# Model Context Protocol (MCP) Client

Offers core services and a user interface for connecting to Model Context Protocol (MCP) servers, enabling AI models to leverage additional capabilities and resources.

## Features

| Feature | Id | Description |
| --- | --- | --- |
| Model Context Protocol (MCP) Client | `CrestApps.OrchardCore.AI.Mcp` | Offers core services and a user interface for connecting to Model Context Protocol (MCP) servers, enabling AI models to leverage additional capabilities and resources. |
| Model Context Protocol (MCP) Local Client | `CrestApps.OrchardCore.AI.Mcp.Stdio` | Extends the Model Context Protocol Client with standard input/output (STDIO) transport for connecting to local MCP servers. Default tenant only; creating or changing a local connection needs `ManageMcpStdioConnections`, and the host can limit the programs under `CrestApps:AI:Mcp:Stdio:AllowedCommands`. |
| Model Context Protocol (MCP) Server | `CrestApps.OrchardCore.AI.Mcp.Server` | Exposes Orchard Core AI tools through the MCP protocol, enabling external MCP-compatible clients to connect and invoke AI capabilities. |

Enable a feature under **Configuration > Features**, or with the `Feature` step of a recipe.

## Dependencies

Enabling a feature of this module enables the features it depends on:

- [`CrestApps.OrchardCore.AI`](../CrestApps.OrchardCore.AI/README.md)
- [`CrestApps.OrchardCore.Resources`](../CrestApps.OrchardCore.Resources/README.md)

## Content resources

- The content item and content type resources return only published items the MCP caller may view (`ViewContent` per item); a draft or older version is returned only to a caller who may also preview or edit the item, and answers "not found" to anyone else.
- The content type resource lists 50 items a page, up to page 200. When more follow, a second, plain-text content ends with the address of the next page: the page goes in the `{page}` variable of the path, or, when the path has none and ends with `{contentType}`, after the type as `?page=2`. When more follow but no address leads there, because the path has no place for a page or the list ends at page 200, the second content says so. A page that shows the caller none of its items names the next page too while more follow; when none follow, the second content says that the page has no items the caller can view.

## Documentation

See [MCP Client Integration](../../CrestApps.Docs/docs/ai/mcp/client.md) in the technical manual.
