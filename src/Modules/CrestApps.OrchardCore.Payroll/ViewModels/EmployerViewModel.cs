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
/// The employer editor's details and registrations.
/// </summary>
public class EmployerViewModel
{
    public string Name { get; set; }

    public string LegalName { get; set; }

    public string TaxId { get; set; }

    public string CountryPack { get; set; }

    public string Currency { get; set; }

    public string LogoPath { get; set; }

    public string SignatoryName { get; set; }

    public string SignatoryTitle { get; set; }

    public string ContactName { get; set; }

    public string ContactEmail { get; set; }

    public string ContactPhone { get; set; }

    public bool Active { get; set; } = true;

    [BindNever]
    public bool ShowStatus { get; set; }

    public IList<EmployerRegistrationRow> Registrations { get; set; } = [];

    public string[] WorkJurisdictions { get; set; } = [];

    /// <summary>
    /// Gets or sets the jurisdictions to choose from: the tax jurisdictions set up under Taxation, the ones the income
    /// tax rules use and any the employer already has.
    /// </summary>
    [BindNever]
    public IList<SelectListItem> JurisdictionOptions { get; set; } = [];

    /// <summary>
    /// Gets or sets the deposit schedules to choose from.
    /// </summary>
    [BindNever]
    public IList<SelectListItem> DepositOptions { get; set; } = [];

    /// <summary>
    /// Gets or sets the tax categories a registration can cover.
    /// </summary>
    [BindNever]
    public IList<SelectListItem> CategoryOptions { get; set; } = [];

    /// <summary>
    /// Gets or sets the site's sales tax registrations, whose return can report the withholding too; empty when the site
    /// files no sales tax.
    /// </summary>
    [BindNever]
    public IList<SelectListItem> CombinedReturnOptions { get; set; } = [];

    /// <summary>
    /// Gets or sets the rows of the assigned rates: one dated value of one tax each.
    /// </summary>
    public IList<EmployerTaxValueRow> TaxValueRows { get; set; } = [];

    /// <summary>
    /// Gets or sets the taxes the Assigned Rates card shows.
    /// </summary>
    [BindNever]
    public IList<EmployerTaxValueEditor> TaxEditors { get; set; } = [];

    /// <summary>
    /// Gets or sets the rows of the taxes calculated elsewhere.
    /// </summary>
    public IList<EmployerTaxExceptionRow> TaxExceptions { get; set; } = [];

    /// <summary>
    /// Gets or sets the tax codes to suggest for a tax calculated elsewhere.
    /// </summary>
    [BindNever]
    public IList<string> TaxCodeOptions { get; set; } = [];

    /// <summary>
    /// Gets or sets the rows of how many people the employer has.
    /// </summary>
    public IList<EmployerHeadcountRow> Headcounts { get; set; } = [];

    /// <summary>
    /// Gets or sets the rows of the approved private plans.
    /// </summary>
    public IList<EmployerPrivatePlanRow> PrivatePlans { get; set; } = [];

    /// <summary>
    /// Gets or sets the programs a private plan can replace: those the income tax rules name.
    /// </summary>
    [BindNever]
    public IList<SelectListItem> ProgramOptions { get; set; } = [];
}
