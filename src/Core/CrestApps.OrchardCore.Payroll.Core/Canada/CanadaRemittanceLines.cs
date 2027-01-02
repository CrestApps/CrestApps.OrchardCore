using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.Taxation.Core.Canada;
using CrestApps.OrchardCore.Taxation.Models;

namespace CrestApps.OrchardCore.Payroll.Core.Canada;

/// <summary>
/// The lines of a remittance.
/// </summary>
public static class CanadaRemittanceLines
{
    /// <summary>CPP and CPP2, or QPP and QPP2.</summary>
    public const string Pension = "Pension";

    /// <summary>Employment insurance.</summary>
    public const string EmploymentInsurance = "EmploymentInsurance";

    /// <summary>The Quebec parental insurance plan.</summary>
    public const string ParentalInsurance = "ParentalInsurance";

    /// <summary>The health services fund.</summary>
    public const string HealthServicesFund = "HealthServicesFund";

    /// <summary>Income tax.</summary>
    public const string IncomeTax = "IncomeTax";

    /// <summary>Every other tax of the agency.</summary>
    public const string Other = "Other";
}
