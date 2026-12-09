using CrestApps.OrchardCore.Taxation.Models;

namespace CrestApps.OrchardCore.Taxation.Core.Services;

/// <summary>
/// Rules about tax returns that the Tax Returns page and the AI tools both apply.
/// </summary>
public static class TaxReturnRules
{
    /// <summary>
    /// Whether a return can be removed: only a draft with no payment. A return ready, filed or amended is a record of
    /// what the business filed, and a draft with payments holds them.
    /// </summary>
    /// <param name="taxReturn">The return.</param>
    /// <returns><see langword="true"/> when it can be removed.</returns>
    public static bool CanDelete(TaxReturn taxReturn)
    {
        ArgumentNullException.ThrowIfNull(taxReturn);

        return taxReturn.Status == TaxReturnStatus.Draft && taxReturn.Payments.Count == 0;
    }
}
