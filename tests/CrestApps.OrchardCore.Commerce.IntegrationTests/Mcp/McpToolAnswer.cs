namespace CrestApps.OrchardCore.Commerce.IntegrationTests.Mcp;

/// <summary>
/// What an MCP client is told about a tool call.
/// </summary>
/// <param name="IsError">Whether the call failed.</param>
/// <param name="Text">The tool's text.</param>
internal sealed record McpToolAnswer(bool IsError, string Text);
