namespace CrestApps.OrchardCore.Agreements.Models;

/// <summary>
/// A time an agreement was suspended.
/// </summary>
public sealed class AgreementSuspension
{
    /// <summary>
    /// Gets or sets when it was suspended, in UTC.
    /// </summary>
    public DateTime FromUtc { get; set; }

    /// <summary>
    /// Gets or sets when it was resumed, or canceled while suspended, in UTC; <see langword="null"/> while it is
    /// suspended.
    /// </summary>
    public DateTime? ToUtc { get; set; }
}
