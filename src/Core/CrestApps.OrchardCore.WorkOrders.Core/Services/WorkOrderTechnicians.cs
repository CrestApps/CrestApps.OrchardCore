using CrestApps.OrchardCore.WorkOrders.Models;

namespace CrestApps.OrchardCore.WorkOrders.Core.Services;

/// <summary>
/// The technicians a work order asks for first and the ones it never wants sent, as the Technicians card of the work
/// order editor and the <c>updateWorkOrder</c> AI tool set them: someone can't be both wanted and kept away, and being kept
/// away wins.
/// </summary>
public static class WorkOrderTechnicians
{
    /// <summary>
    /// Sets the technicians a work order prefers and the ones it excludes.
    /// </summary>
    /// <param name="workOrder">The work order.</param>
    /// <param name="preferred">The staff member IDs it would like sent; a comma-separated value holds several.</param>
    /// <param name="excluded">The staff member IDs it must never be sent; a comma-separated value holds several.</param>
    public static void Set(WorkOrder workOrder, IEnumerable<string> preferred, IEnumerable<string> excluded)
    {
        ArgumentNullException.ThrowIfNull(workOrder);

        var keptAway = Clean(excluded);

        workOrder.PreferredWorkerIds = [.. Clean(preferred).Where(id => !keptAway.Contains(id))];
        workOrder.ExcludedWorkerIds = keptAway;
    }

    /// <summary>
    /// Splits, trims and de-duplicates a list of IDs as the editor's pickers post them.
    /// </summary>
    /// <param name="ids">The IDs; a comma-separated value holds several.</param>
    /// <returns>The IDs, each once.</returns>
    public static List<string> Clean(IEnumerable<string> ids)
        => [.. (ids ?? []).SelectMany(id => (id ?? string.Empty).Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)).Distinct(StringComparer.Ordinal)];
}
