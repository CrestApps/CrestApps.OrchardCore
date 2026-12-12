namespace CrestApps.OrchardCore.Agreements.Models;

/// <summary>
/// What an entry of usage under an agreement counts.
/// </summary>
public enum AgreementUsageUnit
{
    /// <summary>
    /// Minutes of work, in <see cref="AgreementUsage.Minutes"/>. Every provider that reports time uses it.
    /// </summary>
    Minutes,

    /// <summary>
    /// An amount of money in <see cref="AgreementUsage.Quantity"/>, in <see cref="AgreementUsage.Currency"/>, such as an
    /// amount billed under a retainer.
    /// </summary>
    Money,

    /// <summary>
    /// A number of incidents in <see cref="AgreementUsage.Quantity"/>, such as a ticket solved under a per-incident
    /// agreement.
    /// </summary>
    Incidents,
}
