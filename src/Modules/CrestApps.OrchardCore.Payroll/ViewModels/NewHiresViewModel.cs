using CrestApps.OrchardCore.Payroll.Models;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using OrchardCore.Admin;
using OrchardCore.DisplayManagement;

namespace CrestApps.OrchardCore.Payroll.ViewModels;

/// <summary>
/// The list of new hires.
/// </summary>
public class NewHiresViewModel
{
    public string EmployerId { get; set; }

    public DateOnly From { get; set; }

    public DateOnly To { get; set; }

    public IShape EmployerFilter { get; set; }

    public int WithoutHireDate { get; set; }

    public AdminListContext<NewHireRow> List { get; set; }
}
