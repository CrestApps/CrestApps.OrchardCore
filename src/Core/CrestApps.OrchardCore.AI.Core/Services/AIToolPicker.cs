using System.Security.Claims;
using CrestApps.Core.AI.Models;
using CrestApps.Core.AI.Tooling;
using Microsoft.AspNetCore.Authorization;

namespace CrestApps.OrchardCore.AI.Core.Services;

/// <summary>
/// The editor side of the one rule every picker of AI tools, tool instances, agents or MCP server tools follows, the rule
/// of CrestApps.Core's <see cref="AIToolPickerSelection"/>: a posted selection replaces the saved one only for what the user
/// may pick, and anything else keeps its saved state (kept if saved, never added). So a tampered form adds nothing and an
/// editor who sees less removes nothing. On top of it, a saved name that can't be picked at all by anyone (not one of the
/// known names, such as a deleted instance) is dropped on save, and an old alias is read as the tool's current name. A tool
/// that can't be picked at all, such as the tool of a feature that is off, is different: it stays
/// (<see cref="MergeTools"/>), because it comes back when its feature does and every call is checked again; only a user
/// with <see cref="AIPermissions.AccessAnyAITool"/> may remove it.
/// </summary>
public static class AIToolPicker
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
    /// <param name="known">
    /// The names that can be picked at all: the selectable tools, and the tool instances when the picker lists them. A saved
    /// name that is none of them, such as a removed tool or a deleted instance, is dropped.
    /// </param>
    /// <param name="toolDefinitions">The registered tools, to read an old alias as the tool's current name.</param>
    /// <returns>The names to save: the ticked ones the user may pick, and the saved ones they may not.</returns>
    public static string[] Merge(
        IEnumerable<string> posted,
        IEnumerable<string> saved,
        IEnumerable<string> pickable,
        IEnumerable<string> known,
        AIToolDefinitionOptions toolDefinitions = null)
    {
        var pickableNames = ToLookup(pickable);
        var knownNames = ToLookup(known);

        // A saved name no one can pick any more, such as a deleted instance, is dropped; the rest follow the shared rule.
        var savedNames = Canonicalize(Resolve(saved, toolDefinitions), pickableNames, knownNames)
            .Where(name => knownNames.ContainsKey(name) || pickableNames.ContainsKey(name));

        return AIToolPickerSelection.Apply(
            savedNames,
            Canonicalize(Resolve(posted, toolDefinitions), pickableNames, knownNames),
            pickableNames.ContainsKey,
            StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Gets the saved names a user may not pick, which stay as they are when the user saves.
    /// </summary>
    /// <param name="saved">The names saved before.</param>
    /// <param name="pickable">The names the user may pick.</param>
    /// <param name="known">The names that can be picked at all; a saved name that is none of them is not kept.</param>
    /// <param name="toolDefinitions">The registered tools, to read an old alias as the tool's current name.</param>
    /// <returns>The names the user may not change.</returns>
    public static string[] GetKept(
        IEnumerable<string> saved,
        IEnumerable<string> pickable,
        IEnumerable<string> known,
        AIToolDefinitionOptions toolDefinitions = null)
    {
        var pickableNames = new HashSet<string>(pickable ?? [], StringComparer.OrdinalIgnoreCase);
        var knownNames = ToLookup(known);

        return [.. Resolve(saved, toolDefinitions)
            .Where(name => knownNames.ContainsKey(name) && !pickableNames.Contains(name))
            .Select(name => knownNames[name])
            .Distinct(StringComparer.OrdinalIgnoreCase)];
    }

    /// <summary>
    /// Describes the saved tools a user may not pick, to show them in the editor as chosen by someone with more access.
    /// </summary>
    /// <param name="saved">The names saved before.</param>
    /// <param name="pickable">The names the user may pick.</param>
    /// <param name="known">The names that can be picked at all; a saved name that is none of them is not shown.</param>
    /// <param name="toolDefinitions">The registered tools, for their titles and aliases.</param>
    /// <returns>An entry for each kept tool, ticked.</returns>
    public static ToolEntry[] GetKeptEntries(
        IEnumerable<string> saved,
        IEnumerable<string> pickable,
        IEnumerable<string> known,
        AIToolDefinitionOptions toolDefinitions)
    {
        return [.. GetKept(saved, pickable, known, toolDefinitions)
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

    /// <summary>
    /// Merges the tools a user posted with the ones saved before, for an editor that picks tools only. It is
    /// <see cref="Merge"/>, except that a saved tool that can't be picked at all, such as the tool of a feature that is
    /// off, stays: it comes back with its feature. A user who may remove such tools
    /// (<see cref="MayRemoveUnavailableToolsAsync"/>) sees them ticked, and the ones they untick are removed.
    /// </summary>
    /// <param name="posted">The names the user ticked.</param>
    /// <param name="saved">The names saved before.</param>
    /// <param name="pickable">The names the user may pick.</param>
    /// <param name="toolDefinitions">The registered tools: their selectable tools are the ones that can be picked at all.</param>
    /// <param name="mayRemoveUnavailable">Whether the user may remove a saved tool that can't be picked at all.</param>
    /// <returns>The names to save.</returns>
    public static string[] MergeTools(
        IEnumerable<string> posted,
        IEnumerable<string> saved,
        IEnumerable<string> pickable,
        AIToolDefinitionOptions toolDefinitions,
        bool mayRemoveUnavailable)
    {
        ArgumentNullException.ThrowIfNull(toolDefinitions);

        var pickableNames = ToLookup(pickable);
        var selectableNames = ToLookup(toolDefinitions.GetSelectableToolNames());

        // A saved tool that can't be picked at all is kept by the shared rule; a user who may remove such tools may also
        // "pick" them, which lets them untick one but never add a name that was not saved.
        var removableNames = mayRemoveUnavailable
            ? new HashSet<string>(GetUnavailableTools(saved, toolDefinitions), StringComparer.OrdinalIgnoreCase)
            : [];

        return AIToolPickerSelection.Apply(
            Canonicalize(Resolve(saved, toolDefinitions), pickableNames, selectableNames),
            Canonicalize(Resolve(posted, toolDefinitions), pickableNames, selectableNames),
            name => pickableNames.ContainsKey(name) || removableNames.Contains(name),
            StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Gets the saved tools that can't be picked at all, such as the tool of a feature that is off or a removed tool. The
    /// editors show them as unavailable, and <see cref="MergeTools"/> keeps them.
    /// </summary>
    /// <param name="saved">The names saved before.</param>
    /// <param name="toolDefinitions">The registered tools.</param>
    /// <returns>The saved names that are not a selectable tool, under an old alias's current name.</returns>
    public static string[] GetUnavailableTools(IEnumerable<string> saved, AIToolDefinitionOptions toolDefinitions)
    {
        ArgumentNullException.ThrowIfNull(toolDefinitions);

        var selectable = new HashSet<string>(toolDefinitions.GetSelectableToolNames(), StringComparer.OrdinalIgnoreCase);

        return [.. Resolve(saved, toolDefinitions)
            .Where(name => !selectable.Contains(name))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Order(StringComparer.OrdinalIgnoreCase)];
    }

    /// <summary>
    /// Gets the saved tools and tool instances that need an approval and that a user may pick, for a list whose callers
    /// can't give an approval, such as the tools of the MCP server. Such a list doesn't offer them, but the user may remove
    /// a saved one: add these names to the pickable ones of <see cref="Merge"/> and <see cref="GetKept"/>. They are saved
    /// already, so that never adds one.
    /// </summary>
    /// <param name="evaluator">The tool access evaluator.</param>
    /// <param name="user">The editing user.</param>
    /// <param name="saved">The names saved before.</param>
    /// <param name="toolDefinitions">The registered tools.</param>
    /// <param name="instanceNames">The names of the tool instances that need an approval and that the user may pick.</param>
    /// <returns>An entry for each saved one, ticked.</returns>
    public static async Task<ToolEntry[]> GetSavedNeedingApprovalAsync(
        this IAIToolAccessEvaluator evaluator,
        ClaimsPrincipal user,
        IEnumerable<string> saved,
        AIToolDefinitionOptions toolDefinitions,
        IEnumerable<string> instanceNames)
    {
        ArgumentNullException.ThrowIfNull(evaluator);
        ArgumentNullException.ThrowIfNull(toolDefinitions);

        var instances = ToLookup(instanceNames);
        var tools = (await evaluator.GetPickableToolsAsync(user, toolDefinitions))
            .Where(tool => tool.Value.RequiresApproval)
            .ToDictionary(tool => tool.Key, tool => tool.Value, StringComparer.OrdinalIgnoreCase);

        return [.. GetTicked(saved, toolDefinitions)
            .Where(name => tools.ContainsKey(name) || instances.ContainsKey(name))
            .Select(name => new ToolEntry
            {
                ItemId = tools.ContainsKey(name) ? tools.Keys.First(key => string.Equals(key, name, StringComparison.OrdinalIgnoreCase)) : instances[name],
                DisplayText = tools.TryGetValue(name, out var tool) && !string.IsNullOrEmpty(tool.Title) ? tool.Title : name,
                IsSelected = true,
            })
            .OrderBy(entry => entry.DisplayText, StringComparer.OrdinalIgnoreCase)];
    }

    /// <summary>
    /// Gets the saved names to show ticked: each read as its tool's current name when it is an old alias, compared without
    /// case, so a tool saved under an alias or in other casing is ticked in the editor.
    /// </summary>
    /// <param name="saved">The names saved before.</param>
    /// <param name="toolDefinitions">The registered tools, to read an old alias as the tool's current name.</param>
    /// <returns>The ticked names.</returns>
    public static HashSet<string> GetTicked(IEnumerable<string> saved, AIToolDefinitionOptions toolDefinitions = null)
        => new(Resolve(saved, toolDefinitions), StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Whether a user may remove the saved tools that can't be picked at all: only a user who may pick every tool.
    /// </summary>
    /// <param name="authorizationService">The authorization service.</param>
    /// <param name="user">The editing user.</param>
    /// <returns><see langword="true"/> when the user holds <see cref="AIPermissions.AccessAnyAITool"/>.</returns>
    public static async Task<bool> MayRemoveUnavailableToolsAsync(this IAuthorizationService authorizationService, ClaimsPrincipal user)
    {
        ArgumentNullException.ThrowIfNull(authorizationService);

        return user is not null && await authorizationService.AuthorizeAsync(user, AIPermissions.AccessAnyAITool);
    }

    /// <summary>
    /// Gets the names of the tools that can be picked at all, whoever picks them.
    /// </summary>
    /// <param name="toolDefinitions">The registered tools.</param>
    /// <returns>The names of the selectable tools.</returns>
    public static IEnumerable<string> GetSelectableToolNames(this AIToolDefinitionOptions toolDefinitions)
    {
        ArgumentNullException.ThrowIfNull(toolDefinitions);

        return toolDefinitions.GetSelectableTools().Keys;
    }

    /// <summary>
    /// Gets the names of every stored tool instance, whoever may pick them.
    /// </summary>
    /// <param name="instanceAccessor">The tool instance accessor.</param>
    /// <param name="cancellationToken">The token used to cancel the operation.</param>
    /// <returns>The names of the stored tool instances.</returns>
    public static async Task<string[]> GetInstanceNamesAsync(this IAIToolInstanceAccessor instanceAccessor, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(instanceAccessor);

        var instances = await instanceAccessor.GetAllInstancesAsync(cancellationToken);

        return [.. (instances ?? []).Select(instance => instance.Name)];
    }

    private static IEnumerable<string> Resolve(IEnumerable<string> names, AIToolDefinitionOptions toolDefinitions)
    {
        return (names ?? [])
            .Where(name => !string.IsNullOrEmpty(name))
            .Select(name => toolDefinitions?.ResolveToolName(name) ?? name);
    }

    // Each name in the casing of the pickable or known name it matches, so the stored names follow the registered ones.
    private static IEnumerable<string> Canonicalize(
        IEnumerable<string> names,
        Dictionary<string, string> pickableNames,
        Dictionary<string, string> knownNames)
    {
        return names.Select(name => pickableNames.TryGetValue(name, out var pickable)
            ? pickable
            : knownNames.TryGetValue(name, out var known) ? known : name);
    }

    private static Dictionary<string, string> ToLookup(IEnumerable<string> names)
    {
        var lookup = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        foreach (var name in names ?? [])
        {
            if (!string.IsNullOrEmpty(name))
            {
                lookup.TryAdd(name, name);
            }
        }

        return lookup;
    }
}
