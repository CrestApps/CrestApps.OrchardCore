using CrestApps.OrchardCore.Rates;
using CrestApps.OrchardCore.TimeTracker.Models;
using CrestApps.OrchardCore.TimeTracker.Services;

namespace CrestApps.OrchardCore.TimeTracker.Approvals.Services;

/// <summary>
/// Which time is billed. A stage is billed when it counts toward the Billable category (by code or name), or when
/// there is no Billable category at all, the same rule the rate resolver applies (decision D-11: billable is the
/// stage's category, never a flag on the entry). An entry is billed when its stage is, and the record it was logged on
/// doesn't say otherwise, as posting decides.
/// </summary>
internal sealed class TimeStageBilling
{
    private readonly ITimeStageManager _stages;
    private readonly ITimeCategoryManager _categories;
    private readonly IEnumerable<ITimeEntryBillingRule> _rules;

    private Dictionary<string, TimeStage> _byId;
    private string _billableCategoryId;
    private bool _loaded;

    public TimeStageBilling(ITimeStageManager stages, ITimeCategoryManager categories, IEnumerable<ITimeEntryBillingRule> rules)
    {
        _stages = stages;
        _categories = categories;
        _rules = rules;
    }

    /// <summary>
    /// Gets whether an entry's time is billed: time on a fixed-price project, or on a ticket marked no charge, isn't,
    /// whatever its stage.
    /// </summary>
    public async Task<bool> IsBillableAsync(TimeEntry entry, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(entry);

        if (!await IsBillableAsync(entry.StageId, cancellationToken))
        {
            return false;
        }

        foreach (var rule in _rules)
        {
            if (!await rule.IsBillableAsync(entry, cancellationToken))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>
    /// Gets whether a stage's time is billed.
    /// </summary>
    public async Task<bool> IsBillableAsync(string stageId, CancellationToken cancellationToken = default)
    {
        await LoadAsync(cancellationToken);

        if (_billableCategoryId is null)
        {
            return true;
        }

        return !string.IsNullOrEmpty(stageId)
            && _byId.TryGetValue(stageId, out var stage)
            && stage.CategoryIds.Contains(_billableCategoryId, StringComparer.Ordinal);
    }

    /// <summary>
    /// Gets a stage by id.
    /// </summary>
    public async Task<TimeStage> FindAsync(string stageId, CancellationToken cancellationToken = default)
    {
        await LoadAsync(cancellationToken);

        return !string.IsNullOrEmpty(stageId) && _byId.TryGetValue(stageId, out var stage) ? stage : null;
    }

    private async Task LoadAsync(CancellationToken cancellationToken)
    {
        if (_loaded)
        {
            return;
        }

        _byId = (await _stages.GetAllAsync(cancellationToken)).ToDictionary(stage => stage.ItemId, StringComparer.Ordinal);
        _billableCategoryId = (await _categories.GetAllAsync(cancellationToken))
            .FirstOrDefault(category => string.Equals(category.Code, RatesConstants.BillableCategory, StringComparison.OrdinalIgnoreCase)
                || string.Equals(category.Name, RatesConstants.BillableCategory, StringComparison.OrdinalIgnoreCase))?.ItemId;
        _loaded = true;
    }
}
