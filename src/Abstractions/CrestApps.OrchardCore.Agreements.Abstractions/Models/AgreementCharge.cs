namespace CrestApps.OrchardCore.Agreements.Models;

/// <summary>
/// Marks a record charged to an agreement, kept in the record's <c>Properties</c>, such as a billable item that draws a
/// retainer's money (plan M09 C).
/// </summary>
public sealed class AgreementCharge
{
    /// <summary>
    /// Gets or sets the agreement.
    /// </summary>
    public string AgreementId { get; set; }

    /// <summary>
    /// Gets or sets the entitlement the record draws, if it names one.
    /// </summary>
    public string EntitlementId { get; set; }
}