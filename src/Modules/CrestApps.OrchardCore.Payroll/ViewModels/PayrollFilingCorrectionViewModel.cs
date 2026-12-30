using CrestApps.OrchardCore.Payroll.Models;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.Rendering;
using OrchardCore.Admin;
using OrchardCore.DisplayManagement;

namespace CrestApps.OrchardCore.Payroll.ViewModels;

/// <summary>
/// An amount typed on a draft filing in place of what the form worked out.
/// </summary>
public class PayrollFilingCorrectionViewModel
{
    /// <summary>
    /// Gets or sets the person's profile and the jurisdiction of their statement, joined by a bar, or nothing for the
    /// filing.
    /// </summary>
    public string Person { get; set; }

    /// <summary>
    /// Gets or sets the box, as "person:" or "filing:" and its number.
    /// </summary>
    public string Box { get; set; }

    public string Amount { get; set; }

    public string Reason { get; set; }

    public bool Remove { get; set; }
}
