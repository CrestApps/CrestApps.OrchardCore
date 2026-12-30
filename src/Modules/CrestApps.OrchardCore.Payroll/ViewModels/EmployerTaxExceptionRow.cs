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
/// A row of the taxes calculated elsewhere: a jurisdiction or one of its taxes until a day.
/// </summary>
public class EmployerTaxExceptionRow
{
    public string Jurisdiction { get; set; }

    public string TaxCode { get; set; }

    public string Reason { get; set; }

    public DateOnly? LastDay { get; set; }

    [BindNever]
    public string RecordedBy { get; set; }

    [BindNever]
    public DateTimeOffset? RecordedOn { get; set; }
}
