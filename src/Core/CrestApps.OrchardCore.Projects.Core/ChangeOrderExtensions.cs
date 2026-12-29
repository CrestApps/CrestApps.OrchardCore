using CrestApps.OrchardCore.Projects.Models;

namespace CrestApps.OrchardCore.Projects.Core;

/// <summary>
/// What every way to move a change order shares.
/// </summary>
public static class ChangeOrderExtensions
{
    /// <summary>
    /// Takes a submitted change order back to a draft, to be changed and submitted again.
    /// </summary>
    /// <param name="changeOrder">The change order.</param>
    public static void ReturnToDraft(this ChangeOrder changeOrder)
    {
        ArgumentNullException.ThrowIfNull(changeOrder);

        changeOrder.Status = ChangeOrderStatus.Draft;
        changeOrder.SubmittedUtc = null;
        changeOrder.SubmittedByUserId = null;
    }

    /// <summary>
    /// Sets the effort and the amount of a change order, and who set them when they differ from what it had.
    /// </summary>
    /// <param name="changeOrder">The change order.</param>
    /// <param name="effortDeltaMinutes">The effort the change adds, in minutes.</param>
    /// <param name="amountDelta">The amount the change adds to the budget.</param>
    /// <param name="userId">Who sets them.</param>
    public static void SetFigures(this ChangeOrder changeOrder, int effortDeltaMinutes, decimal amountDelta, string userId)
    {
        ArgumentNullException.ThrowIfNull(changeOrder);

        if (changeOrder.EffortDeltaMinutes == effortDeltaMinutes && changeOrder.AmountDelta == amountDelta)
        {
            return;
        }

        changeOrder.EffortDeltaMinutes = effortDeltaMinutes;
        changeOrder.AmountDelta = amountDelta;
        changeOrder.FiguresChangedByUserId = userId;
    }

    /// <summary>
    /// Lists the people who never decide a change order, because the figures or the request are their own: who wrote it,
    /// who last changed its effort or amount, and who submitted it.
    /// </summary>
    /// <param name="changeOrder">The change order.</param>
    /// <returns>Their user ids.</returns>
    public static IReadOnlyList<string> GetOwnUserIds(this ChangeOrder changeOrder)
    {
        ArgumentNullException.ThrowIfNull(changeOrder);

        return [.. new[] { changeOrder.OwnerId, changeOrder.FiguresChangedByUserId, changeOrder.SubmittedByUserId }
            .Where(userId => !string.IsNullOrEmpty(userId))
            .Distinct(StringComparer.Ordinal)];
    }
}
