using CrestApps.OrchardCore.Rates.Core.Services;
using CrestApps.OrchardCore.Rates.Models;
using CrestApps.OrchardCore.Rates.ViewModels;
using CrestApps.OrchardCore.TimeTracker.Services;

namespace CrestApps.OrchardCore.Rates.Services;

/// <summary>
/// The rows and columns of the grid a rate card is edited on: the work roles and the time stages in use, and those turned
/// off since the card set a rate for them.
/// </summary>
internal sealed class RateGridAxes
{
    private readonly WorkRoleStore _workRoles;
    private readonly ITimeStageManager _stages;

    public RateGridAxes(WorkRoleStore workRoles, ITimeStageManager stages)
    {
        _workRoles = workRoles;
        _stages = stages;
    }

    /// <summary>
    /// Gets the work roles of a card's grid.
    /// </summary>
    /// <param name="card">The card.</param>
    /// <returns>The roles, by name.</returns>
    public async Task<List<RateGridAxis>> GetRolesAsync(RateCard card)
    {
        var used = card.Lines.Select(line => line.WorkRoleId).Where(id => id is not null).ToHashSet(StringComparer.Ordinal);

        return [.. (await _workRoles.ListAsync(activeOnly: false))
            .Where(role => role.Active || used.Contains(role.ItemId))
            .Select(role => new RateGridAxis(role.ItemId, role.Name, !role.Active))];
    }

    /// <summary>
    /// Gets the time stages of a card's grid.
    /// </summary>
    /// <param name="card">The card.</param>
    /// <returns>The stages, by position.</returns>
    public async Task<List<RateGridAxis>> GetStagesAsync(RateCard card)
    {
        var used = card.Lines.Select(line => line.TimeStageId).Where(id => id is not null).ToHashSet(StringComparer.Ordinal);

        return [.. (await _stages.GetAllAsync())
            .Where(stage => stage.Enabled || used.Contains(stage.ItemId))
            .OrderBy(stage => stage.Position)
            .ThenBy(stage => stage.Name, StringComparer.CurrentCultureIgnoreCase)
            .Select(stage => new RateGridAxis(stage.ItemId, stage.Name, !stage.Enabled))];
    }
}
