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

/// <summary>
/// A row of the new hires: a hire and whether its day has passed.
/// </summary>
public class NewHireRow
{
    public NewHire Hire { get; set; }

    public bool Overdue { get; set; }
}

/// <summary>
/// A hire with what a state's form asks for, and the form that marks it as reported.
/// </summary>
public class NewHireDetailsViewModel
{
    public DateOnly? ReportedOn { get; set; }

    public string Reference { get; set; }

    [BindNever]
    public NewHire Hire { get; set; }

    [BindNever]
    public string EmployerName { get; set; }

    [BindNever]
    public string EmployerTaxId { get; set; }

    [BindNever]
    public IReadOnlyList<string> EmployerAddress { get; set; } = [];

    [BindNever]
    public IReadOnlyList<string> Address { get; set; } = [];

    /// <summary>
    /// Gets or sets the last characters of the person's tax id, for a user who may see tax ids; else <see langword="null"/>.
    /// </summary>
    [BindNever]
    public string TaxIdHint { get; set; }

    [BindNever]
    public bool CanRevealTaxId { get; set; }
}
