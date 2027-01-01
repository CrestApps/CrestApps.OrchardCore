namespace CrestApps.OrchardCore.AI.Mcp.Services;

/// <summary>
/// Ends the shell scope of a tool that answered with an error, so that the scope undoes its work. It never leaves
/// <see cref="McpRequestRun{TParams, TResult}"/>.
/// </summary>
internal sealed class McpToolFailedException : Exception
{
}
