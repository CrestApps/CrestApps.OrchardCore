namespace CrestApps.OrchardCore.FollowUps.Models;

/// <summary>
/// The follow-up settings of the site (Settings &gt; Follow-ups), stored in the site settings as
/// <c>FollowUpSettings</c> and imported with Orchard Core's <c>Settings</c> recipe step.
/// </summary>
public sealed class FollowUpSettings
{
    /// <summary>
    /// The longest ended follow-ups can be kept before they are removed, in days: ten years. Zero keeps them forever.
    /// </summary>
    public const int MaxRetentionDays = 3650;

    /// <summary>
    /// Gets or sets how many days a follow-up is kept after it was completed or canceled; zero keeps it forever.
    /// </summary>
    public int RetentionDays { get; set; } = 365;

    /// <summary>
    /// Gets or sets the settings of each kind, by the kind's name. A kind that is not listed uses its registered
    /// defaults.
    /// </summary>
    public Dictionary<string, FollowUpKindSettings> Kinds { get; set; } = new(StringComparer.OrdinalIgnoreCase);
}
