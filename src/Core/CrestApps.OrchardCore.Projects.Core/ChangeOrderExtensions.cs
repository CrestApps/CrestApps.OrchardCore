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
    }
}
