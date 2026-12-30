using CrestApps.OrchardCore.Payroll.Core.Canada;
using CrestApps.OrchardCore.Payroll.Models;

namespace CrestApps.OrchardCore.Payroll.ViewModels;

/// <summary>
/// The figures of a remittance to the CRA or Revenu Québec.
/// </summary>
public class CanadaRemittanceViewModel
{
    public Employer Employer { get; set; }

    public TaxLiabilityPeriod Period { get; set; }

    public CanadaRemittance Remittance { get; set; }

    public string Account { get; set; }

    public string Schedule { get; set; }

    public int Year { get; set; }
}
