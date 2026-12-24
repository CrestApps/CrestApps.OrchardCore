using CrestApps.OrchardCore.Payroll.Models;

namespace CrestApps.OrchardCore.Psa.Models;

/// <summary>
/// The PSA settings, under Settings > PSA.
/// </summary>
public sealed class PsaSettings
{
    // The pay frequencies time may be approved for, in the editor and in a recipe.
    internal static readonly PayFrequency[] OfferedPeriods = [PayFrequency.Weekly, PayFrequency.Biweekly, PayFrequency.SemiMonthly, PayFrequency.Monthly];

    /// <summary>
    /// Gets or sets the period the time of people without a pay schedule is approved for.
    /// </summary>
    public PayFrequency TimeApprovalPeriod { get; set; } = PayFrequency.Weekly;
}
