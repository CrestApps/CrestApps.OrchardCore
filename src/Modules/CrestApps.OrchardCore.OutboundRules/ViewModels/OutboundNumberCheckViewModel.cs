using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.Rendering;
using OrchardCore.DisplayManagement;

namespace CrestApps.OrchardCore.OutboundRules.ViewModels;

/// <summary>
/// Asks what would happen if a number were contacted now.
/// </summary>
public class OutboundNumberCheckViewModel
{
    /// <summary>
    /// Gets or sets the number.
    /// </summary>
    public string Number { get; set; }

    /// <summary>
    /// Gets or sets the number the person would see.
    /// </summary>
    public string CallerId { get; set; }

    /// <summary>
    /// Gets or sets how the person would be contacted.
    /// </summary>
    public OutboundContactWay Way { get; set; }

    /// <summary>
    /// Gets or sets what the contact is for.
    /// </summary>
    public string Purpose { get; set; }

    /// <summary>
    /// Gets or sets the ways to choose from.
    /// </summary>
    [BindNever]
    public IReadOnlyList<SelectListItem> Ways { get; set; } = [];

    /// <summary>
    /// Gets or sets the purposes to choose from.
    /// </summary>
    [BindNever]
    public IReadOnlyList<SelectListItem> Purposes { get; set; } = [];

    /// <summary>
    /// Gets or sets the form.
    /// </summary>
    [BindNever]
    public IShape Editor { get; set; }

    /// <summary>
    /// Gets or sets the answer, once a number was checked.
    /// </summary>
    [BindNever]
    public OutboundNumberAnswerViewModel Answer { get; set; }
}
