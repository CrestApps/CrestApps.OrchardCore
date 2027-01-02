using CrestApps.OrchardCore.Payroll.Models;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.Rendering;
using OrchardCore.Admin;
using OrchardCore.DisplayManagement;

namespace CrestApps.OrchardCore.Payroll.ViewModels;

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

    /// <summary>
    /// Gets or sets whether only the employer's own taxes are missing, so there is no employee's share.
    /// </summary>
    [BindNever]
    public bool EmployerOnly { get; set; }

    [BindNever]
    public IList<SelectListItem> Runs { get; set; } = [];
}
