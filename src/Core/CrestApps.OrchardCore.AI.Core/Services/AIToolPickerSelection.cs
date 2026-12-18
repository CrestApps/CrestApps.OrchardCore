using System.Security.Claims;
using CrestApps.Core.AI.Models;
using CrestApps.Core.AI.Tooling;

namespace CrestApps.OrchardCore.AI.Core.Services;

/// <summary>
/// The one rule of every editor that picks AI tools, tool instances or MCP server tools: a user changes only what they may
/// pick. What they post is kept only for the items they may pick, and an item that someone with more access chose stays,
/// whatever the post says, so a tampered form adds nothing and an editor who sees less removes nothing:
/// saved = (posted ∩ pickable) ∪ (saved before ∖ pickable).
/// </summary>
public static class AIToolPickerSelection
{
    /// <summary>
    /// Gets the selectable tools a user may pick, the same list the editors show.
    /// </summary>
    /// <param name="evaluator">The tool access evaluator.</param>
    /// <param name="user">The editing user.</param>
    /// <param name="toolDefinitions">The registered tools.</param>
    /// <returns>The tools the user may pick, by name.</returns>
    public static async Task<Dictionary<string, AIToolDefinitionEntry>> GetPickableToolsAsync(
        this IAIToolAccessEvaluator evaluator,
        ClaimsPrincipal user,
        AIToolDefinitionOptions toolDefinitions)
    {
        ArgumentNullException.ThrowIfNull(evaluator);
        ArgumentNullException.ThrowIfNull(toolDefinitions);

        var pickable = new Dictionary<string, AIToolDefinitionEntry>(StringComparer.OrdinalIgnoreCase);

        foreach (var tool in toolDefinitions.GetSelectableTools())
        {
            if (await evaluator.IsAuthorizedAsync(user, tool.Key))
            {
                pickable[tool.Key] = tool.Value;
            }
        }

        return pickable;
    }

    /// <summary>
    /// Merges what a user posted with what was saved before.
    /// </summary>
    /// <param name="posted">The names the user ticked.</param>
    /// <param name="saved">The names saved before.</param>
    /// <param name="pickable">The names the user may pick.</param>
    /// <returns>The names to save: the ticked ones the user may pick, and the saved ones they may not.</returns>
    public static string[] Merge(IEnumerable<string> posted, IEnumerable<string> saved, IEnumerable<string> pickable)
    {
        var pickableNames = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        foreach (var name in pickable ?? [])
        {
            if (!string.IsNullOrEmpty(name))
            {
                pickableNames.TryAdd(name, name);
            }
        }

        var chosen = (posted ?? [])
            .Where(name => name is not null && pickableNames.ContainsKey(name))
            .Select(name => pickableNames[name]);

        return [.. GetKept(saved, pickableNames.Keys).Concat(chosen).Distinct(StringComparer.OrdinalIgnoreCase)];
    }

    /// <summary>
    /// Gets the saved names a user may not pick, which stay as they are when the user saves.
    /// </summary>
    /// <param name="saved">The names saved before.</param>
    /// <param name="pickable">The names the user may pick.</param>
    /// <returns>The names the user may not change.</returns>
    public static string[] GetKept(IEnumerable<string> saved, IEnumerable<string> pickable)
    {
        var pickableNames = new HashSet<string>(pickable ?? [], StringComparer.OrdinalIgnoreCase);

        return [.. (saved ?? [])
            .Where(name => !string.IsNullOrEmpty(name) && !pickableNames.Contains(name))
            .Distinct(StringComparer.OrdinalIgnoreCase)];
    }

    /// <summary>
    /// Describes the saved tools a user may not pick, to show them in the editor as chosen by someone with more access.
    /// </summary>
    /// <param name="saved">The names saved before.</param>
    /// <param name="pickable">The names the user may pick.</param>
    /// <param name="toolDefinitions">The registered tools, for their titles.</param>
    /// <returns>An entry for each kept tool, ticked.</returns>
    public static ToolEntry[] GetKeptEntries(IEnumerable<string> saved, IEnumerable<string> pickable, AIToolDefinitionOptions toolDefinitions)
    {
        return [.. GetKept(saved, pickable)
            .Select(name => new ToolEntry
            {
                ItemId = name,
                DisplayText = toolDefinitions is not null && toolDefinitions.TryGetTool(name, out var tool) && !string.IsNullOrEmpty(tool.Title)
                    ? tool.Title
                    : name,
                IsSelected = true,
            })
            .OrderBy(entry => entry.DisplayText, StringComparer.OrdinalIgnoreCase)];
    }
}
