namespace CrestApps.OrchardCore.OutboundRules.Models;

/// <summary>
/// How a contact is judged without making it.
/// </summary>
public sealed record OutboundPreviewOptions
{
    /// <summary>
    /// Gets the time to judge it for; <see langword="null"/> for now.
    /// </summary>
    public DateTime? AtUtc { get; init; }

    /// <summary>
    /// Gets a value indicating whether every family counts, also one that only records.
    /// </summary>
    public bool AsIfEnforced { get; init; }
}
