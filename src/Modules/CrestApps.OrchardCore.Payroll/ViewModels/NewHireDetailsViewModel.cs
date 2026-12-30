using CrestApps.OrchardCore.Payroll.Models;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using OrchardCore.Admin;
using OrchardCore.DisplayManagement;

namespace CrestApps.OrchardCore.Payroll.ViewModels;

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
