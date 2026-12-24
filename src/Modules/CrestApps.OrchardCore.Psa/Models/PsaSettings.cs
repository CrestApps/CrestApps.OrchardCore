using CrestApps.OrchardCore.Payroll.Models;

namespace CrestApps.OrchardCore.Psa.Models;

/// <summary>
/// The PSA settings, under Settings > PSA.
/// </summary>
public sealed class PsaSettings
{
    /// <summary>
    /// Gets or sets the period the time of people without a pay schedule is approved for.
    /// </summary>
    public PayFrequency TimeApprovalPeriod { get; set; } = PayFrequency.Weekly;
}
