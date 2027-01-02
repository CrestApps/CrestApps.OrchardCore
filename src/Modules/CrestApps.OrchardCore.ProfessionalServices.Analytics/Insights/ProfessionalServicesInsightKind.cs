namespace CrestApps.OrchardCore.ProfessionalServices.Analytics.Insights;

/// <summary>
/// What an insight is about.
/// </summary>
public enum ProfessionalServicesInsightKind
{
    /// <summary>
    /// More tickets than usual: on the site, a desk or an account.
    /// </summary>
    TicketVolume,

    /// <summary>
    /// An agreement showing signs of trouble: entitlement burn, an end without a renewal, margin, service level
    /// breaches or rising tickets.
    /// </summary>
    AtRiskAgreement,
}
