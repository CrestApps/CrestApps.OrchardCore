using OrchardCore.Admin;

namespace CrestApps.OrchardCore.Invoicing.ViewModels;

/// <summary>
/// The billing review queue.
/// </summary>
public class BillingReviewIndexViewModel
{
    public BillingReviewIndexOptions Options { get; set; } = new();

    public AdminListContext List { get; set; }

    /// <summary>
    /// Gets or sets whether the user may post.
    /// </summary>
    public bool CanPost { get; set; }

    /// <summary>
    /// Gets or sets what the listed items come to, by currency.
    /// </summary>
    public IReadOnlyList<(string Currency, decimal Amount, int Count)> Totals { get; set; } = [];
}
