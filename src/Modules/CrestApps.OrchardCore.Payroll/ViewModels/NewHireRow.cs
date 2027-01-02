using CrestApps.OrchardCore.Payroll.Models;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using OrchardCore.Admin;
using OrchardCore.DisplayManagement;

namespace CrestApps.OrchardCore.Payroll.ViewModels;

/// <summary>
/// A row of the new hires: a hire and whether its day has passed.
/// </summary>
public class NewHireRow
{
    public NewHire Hire { get; set; }

    public bool Overdue { get; set; }
}
