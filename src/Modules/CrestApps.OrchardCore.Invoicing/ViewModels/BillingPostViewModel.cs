using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace CrestApps.OrchardCore.Invoicing.ViewModels;

/// <summary>
/// The posting page: the cut-off day and what it would post.
/// </summary>
public class BillingPostViewModel
{
    public DateOnly CutOffDate { get; set; }

    /// <summary>
    /// Gets or sets the cut-off day the page showed what is posted for.
    /// </summary>
    public DateOnly? PreviewedCutOffDate { get; set; }

    /// <summary>
    /// Gets or sets the fingerprint of the items the page showed: posting posts exactly those, or refuses when they
    /// changed.
    /// </summary>
    public string PreviewToken { get; set; }

    [BindNever]
    public IReadOnlyList<(string PartyName, string Currency, int Count, decimal Amount)> Preview { get; set; } = [];

    [BindNever]
    public int WaitingCount { get; set; }
}
