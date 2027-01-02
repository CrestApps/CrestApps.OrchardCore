using CrestApps.OrchardCore.Payroll.Models;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.Rendering;
using OrchardCore.Admin;
using OrchardCore.DisplayManagement;

namespace CrestApps.OrchardCore.Payroll.ViewModels;

/// <summary>
/// One pay whose taxes differ.
/// </summary>
public class MissingTaxDetailsViewModel
{
    [BindNever]
    public PayTaxCheck Check { get; set; }

    [BindNever]
    public IReadOnlyList<PayTaxReviewDecision> Decisions { get; set; } = [];

    /// <summary>
    /// Gets or sets the choice, or <see langword="null"/> when nothing is left to decide.
    /// </summary>
    [BindNever]
    public MissingTaxChoiceViewModel Choice { get; set; }
}
