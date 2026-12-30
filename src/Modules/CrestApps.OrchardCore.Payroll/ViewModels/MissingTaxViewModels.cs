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

/// <summary>
/// What to do about missing taxes, for one pay or for every pay of a period.
/// </summary>
public class MissingTaxChoiceViewModel
{
    public string EmployerId { get; set; }

    /// <summary>
    /// Gets or sets the pay, or <see langword="null"/> for every pay from one day to another.
    /// </summary>
    public string StatementId { get; set; }

    public DateOnly From { get; set; }

    public DateOnly To { get; set; }

    public PayTaxChoice Choice { get; set; }

    public string RunId { get; set; }

    public int Pays { get; set; } = 1;

    public string Note { get; set; }

    /// <summary>
    /// Gets or sets how many pays it is for.
    /// </summary>
    [BindNever]
    public int Count { get; set; }

    [BindNever]
    public IList<SelectListItem> Runs { get; set; } = [];
}
