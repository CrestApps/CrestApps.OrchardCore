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
/// An employer's figures for a levy in a year, as typed on its Canada card.
/// </summary>
public class CanadaLevyRow
{
    public string TaxCode { get; set; }

    public int? Year { get; set; }

    public string Rate { get; set; }

    public string Exemption { get; set; }

    public string EstimatedPayroll { get; set; }

    public string Credit { get; set; }
}
