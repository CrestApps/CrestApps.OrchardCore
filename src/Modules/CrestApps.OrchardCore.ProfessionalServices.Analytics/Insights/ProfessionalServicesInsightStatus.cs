namespace CrestApps.OrchardCore.ProfessionalServices.Analytics.Insights;

/// <summary>
/// Where an insight stands.
/// </summary>
public enum ProfessionalServicesInsightStatus
{
    /// <summary>
    /// Found and waiting for a person.
    /// </summary>
    Open,

    /// <summary>
    /// A person said it needs nothing; it stays dismissed while its signal is the same.
    /// </summary>
    Dismissed,

    /// <summary>
    /// A person dealt with it; it stays handled while its signal is the same.
    /// </summary>
    Handled,

    /// <summary>
    /// The detection no longer finds the signal.
    /// </summary>
    Cleared,
}
