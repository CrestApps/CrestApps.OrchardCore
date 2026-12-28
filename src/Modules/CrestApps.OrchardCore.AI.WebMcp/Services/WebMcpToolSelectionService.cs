using System.Security.Claims;
using CrestApps.Core.AI;
using CrestApps.Core.AI.Models;
using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.AI.Core.Services;
using CrestApps.OrchardCore.AI.Core.ViewModels;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Options;

namespace CrestApps.OrchardCore.AI.WebMcp.Services;

/// <summary>
/// Builds the tool pickers of the WebMCP settings and the WebMCP part from the selectable tools and tool instances
/// the current user may assign, and merges what the user picked into a stored selection.
/// </summary>
internal sealed class WebMcpToolSelectionService
{
    private readonly AIToolDefinitionOptions _toolDefinitions;
    private readonly IAIToolInstanceAccessor _instanceAccessor;
    private readonly IAIToolAccessEvaluator _toolAccessEvaluator;
    private readonly AIOptions _aiOptions;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="WebMcpToolSelectionService"/> class.
    /// </summary>
    /// <param name="toolDefinitions">The registered AI tool definitions.</param>
    /// <param name="instanceAccessor">The accessor of the tool instances the current user may assign.</param>
    /// <param name="toolAccessEvaluator">The evaluator of the per-tool permission.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public WebMcpToolSelectionService(
        IOptions<AIToolDefinitionOptions> toolDefinitions,
        IAIToolInstanceAccessor instanceAccessor,
        IAIToolAccessEvaluator toolAccessEvaluator,
        IOptions<AIOptions> aiOptions,
        IStringLocalizer<WebMcpToolSelectionService> stringLocalizer)
    {
        _aiOptions = aiOptions.Value;
        _toolDefinitions = toolDefinitions.Value;
        _instanceAccessor = instanceAccessor;
        _toolAccessEvaluator = toolAccessEvaluator;
        S = stringLocalizer;
    }

    /// <summary>
    /// Gets the registered tools, for the titles of the tools the editor shows.
    /// </summary>
    public AIToolDefinitionOptions ToolDefinitions => _toolDefinitions;

    /// <summary>
    /// Gets the selectable tools the user may use, by tool key.
    /// </summary>
    /// <param name="user">The user.</param>
    /// <returns>The tools.</returns>
    public async Task<Dictionary<string, AIToolDefinitionEntry>> GetAccessibleToolsAsync(ClaimsPrincipal user)
    {
        // A tool that needs an approval is never given to the browser, because nobody can approve its call, so it isn't listed.
        return (await _toolAccessEvaluator.GetPickableToolsAsync(user, _toolDefinitions))
            .Where(tool => !tool.Value.RequiresApproval)
            .ToDictionary(tool => tool.Key, tool => tool.Value, StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Gets the names that can be picked at all: the selectable tools and every stored tool instance. A stored name that
    /// is none of them, such as a removed tool or a deleted instance, is dropped on save.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The names.</returns>
    public async Task<string[]> GetKnownNamesAsync(CancellationToken cancellationToken = default)
        => [.. _toolDefinitions.GetSelectableToolNames().Concat(await _instanceAccessor.GetInstanceNamesAsync(cancellationToken))];

    /// <summary>
    /// Gets the tool instances the current user may assign.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The tool instances.</returns>
    public async Task<IList<AIToolInstance>> GetAccessibleInstancesAsync(CancellationToken cancellationToken = default)
        => [.. (await _instanceAccessor.GetAccessibleInstancesAsync(cancellationToken))
            .Where(instance => !_aiOptions.GetEffectiveAccess(instance).RequiresApproval)];

    /// <summary>
    /// Gets the saved tools and tool instances that need an approval and that the user may pick. They aren't offered, and
    /// the user may only remove them.
    /// </summary>
    /// <param name="user">The user.</param>
    /// <param name="saved">The saved selection.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>An entry for each of them.</returns>
    public async Task<ToolEntry[]> GetSavedNeedingApprovalAsync(ClaimsPrincipal user, IEnumerable<string> saved, CancellationToken cancellationToken = default)
        => await _toolAccessEvaluator.GetSavedNeedingApprovalAsync(user, saved, _toolDefinitions, (await _instanceAccessor.GetAccessibleInstancesAsync(cancellationToken))
            .Where(instance => _aiOptions.GetEffectiveAccess(instance).RequiresApproval)
            .Select(instance => instance.Name));

    /// <summary>
    /// Fills the tool picker with the accessible tools, grouped by category, and marks the selected ones.
    /// </summary>
    /// <param name="model">The tool picker.</param>
    /// <param name="accessibleTools">The tools the user may use.</param>
    /// <param name="selected">The selected tool names.</param>
    public void PopulateTools(EditProfileToolsViewModel model, Dictionary<string, AIToolDefinitionEntry> accessibleTools, IEnumerable<string> selected)
    {
        // A tool saved under an old alias is ticked under its current name.
        var selectedNames = AIToolPicker.GetTicked(selected, _toolDefinitions);

        model.Tools = accessibleTools
            .GroupBy(tool => tool.Value.Category ?? S["Miscellaneous"])
            .OrderBy(group => group.Key)
            .ToDictionary(group => group.Key, group => group.Select(entry => new ToolEntry
            {
                ItemId = entry.Key,
                DisplayText = entry.Value.Title,
                Description = entry.Value.Description,
                IsSelected = selectedNames.Contains(entry.Key),
            }).OrderBy(entry => entry.DisplayText).ToArray());
    }

    /// <summary>
    /// Fills the tool instance picker with the accessible instances and marks the selected ones.
    /// </summary>
    /// <param name="model">The tool instance picker.</param>
    /// <param name="accessibleInstances">The instances the user may assign.</param>
    /// <param name="selected">The selected tool names.</param>
    public static void PopulateInstances(EditToolInstancesViewModel model, IEnumerable<AIToolInstance> accessibleInstances, IEnumerable<string> selected)
    {
        var selectedNames = new HashSet<string>(selected ?? [], StringComparer.OrdinalIgnoreCase);

        model.Instances = accessibleInstances
            .Select(instance => new ToolInstanceEntry
            {
                Name = instance.Name,
                Description = instance.Description,
                IsSelected = selectedNames.Contains(instance.Name),
            })
            .OrderBy(entry => entry.Name, StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }

    /// <summary>
    /// Merges what the user picked into the stored selection with the rule every tool picker uses
    /// (<see cref="AIToolPicker"/>): a user only changes the tools they may assign, the tools they may not see stay
    /// as they were, and names that can't be picked at all are dropped.
    /// </summary>
    /// <param name="current">The stored selection.</param>
    /// <param name="accessibleToolKeys">The keys of the tools the user may use.</param>
    /// <param name="accessibleInstanceNames">The names of the tool instances the user may assign.</param>
    /// <param name="knownNames">The names that can be picked at all, from <see cref="GetKnownNamesAsync"/>.</param>
    /// <param name="toolsModel">The posted tool picker.</param>
    /// <param name="instancesModel">The posted tool instance picker.</param>
    /// <param name="toolDefinitions">The registered tools, to read an old alias as the tool's current name.</param>
    /// <returns>The new selection.</returns>
    public static List<string> Merge(
        IEnumerable<string> current,
        IEnumerable<string> accessibleToolKeys,
        IEnumerable<string> accessibleInstanceNames,
        IEnumerable<string> knownNames,
        EditProfileToolsViewModel toolsModel,
        EditToolInstancesViewModel instancesModel,
        AIToolDefinitionOptions toolDefinitions = null)
    {
        var selectedToolKeys = toolsModel?.GetSelectedToolNames() ?? [];

        var selectedInstanceNames = instancesModel?.Instances?
            .Where(entry => entry.IsSelected)
            .Select(entry => entry.Name) ?? [];

        return [.. AIToolPicker.Merge(
            selectedToolKeys.Concat(selectedInstanceNames),
            current,
            (accessibleToolKeys ?? []).Concat(accessibleInstanceNames ?? []),
            knownNames,
            toolDefinitions)];
    }
}
