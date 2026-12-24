using CrestApps.OrchardCore.Banking.AchOrigination.Models;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using OrchardCore.DisplayManagement;

namespace CrestApps.OrchardCore.Banking.AchOrigination.ViewModels;

/// <summary>
/// The page where a person says which payment a return is about, when what the bank sent does not settle it.
/// </summary>
public class AchReturnPaymentViewModel
{
    /// <summary>
    /// Gets or sets the chosen payment.
    /// </summary>
    public string OwnerId { get; set; }

    /// <summary>
    /// Gets or sets the return.
    /// </summary>
    [BindNever]
    public AchReturnItem Item { get; set; }

    /// <summary>
    /// Gets or sets the payments with the return's trace number.
    /// </summary>
    [BindNever]
    public IReadOnlyList<AchOriginatedEntry> Payments { get; set; } = [];

    /// <summary>
    /// Gets or sets the editor of the page's fields.
    /// </summary>
    [BindNever]
    public IShape Editor { get; set; }
}
