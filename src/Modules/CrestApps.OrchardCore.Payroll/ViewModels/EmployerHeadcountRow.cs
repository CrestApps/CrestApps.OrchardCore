using CrestApps.OrchardCore.Addresses.Core.Editing;
using CrestApps.OrchardCore.Payroll.Core.Canada;
using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.Taxation.Services;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.Rendering;
using OrchardCore.Admin;
using OrchardCore.DisplayManagement;

namespace CrestApps.OrchardCore.Payroll.ViewModels;

/// <summary>
/// A row of the employer's size: how many people in a jurisdiction from a pay date on.
/// </summary>
public class EmployerHeadcountRow
{
    public string Jurisdiction { get; set; }

    public int? Employees { get; set; }

    public DateOnly? From { get; set; }
}
