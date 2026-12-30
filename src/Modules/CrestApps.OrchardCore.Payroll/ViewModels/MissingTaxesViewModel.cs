using CrestApps.OrchardCore.Payroll.Models;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.Rendering;
using OrchardCore.Admin;
using OrchardCore.DisplayManagement;

namespace CrestApps.OrchardCore.Payroll.ViewModels;

/// <summary>
/// The missing taxes page: the pay whose taxes aren't what the rules in effect now come to.
/// </summary>
public class MissingTaxesViewModel
{
    public string EmployerId { get; set; }

    public DateOnly From { get; set; }

    public DateOnly To { get; set; }

    [BindNever]
    public IShape EmployerFilter { get; set; }

    [BindNever]
    public IReadOnlyList<PayTaxCheck> Checks { get; set; } = [];

    [BindNever]
    public AdminListContext List { get; set; }

    [BindNever]
    public IReadOnlyList<PayTaxReview> Reviews { get; set; } = [];

    /// <summary>
    /// Gets or sets the choice for everything listed, or <see langword="null"/> when nothing is left to decide.
    /// </summary>
    [BindNever]
    public MissingTaxChoiceViewModel Choice { get; set; }
}
