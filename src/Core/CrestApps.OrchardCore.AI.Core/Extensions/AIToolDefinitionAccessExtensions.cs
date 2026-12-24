using CrestApps.Core.AI.Tooling;

namespace CrestApps.OrchardCore.AI.Core.Extensions;

/// <summary>
/// Reads what the rule of a registered AI tool means for callers nobody vouches for.
/// </summary>
public static class AIToolDefinitionAccessExtensions
{
    /// <summary>
    /// Determines whether the tool may be given to callers who are not signed in, such as the visitors of a public chat or
    /// a storefront's browser agent: its rule lets anyone call it, an administrator can select it, and it runs without a
    /// person's approval. A visitor's approval protects nobody, so a tool that asks for one is left out.
    /// </summary>
    /// <remarks>
    /// A system tool or a hidden tool, such as the framework's tools for uploaded documents and MCP connections, never
    /// counts, because nobody picks it. Whether a call runs is decided by the tool's rule, not here.
    /// </remarks>
    /// <param name="definitions">The registered tools.</param>
    /// <param name="toolName">The name of the tool, or an earlier name of it.</param>
    /// <returns><see langword="true"/> when the tool may be given to visitors.</returns>
    public static bool IsSafeForVisitors(this AIToolDefinitionOptions definitions, string toolName)
    {
        return definitions is not null &&
            definitions.TryGetTool(toolName?.Trim(), out var tool) &&
            tool.IsSelectable() &&
            tool.AccessRule?.IsAnonymousSafe == true &&
            !tool.RequiresApproval;
    }
}
