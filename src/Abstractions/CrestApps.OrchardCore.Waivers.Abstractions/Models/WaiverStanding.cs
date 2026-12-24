namespace CrestApps.OrchardCore.Waivers.Models;

/// <summary>
/// Where a person stands with one waiver document.
/// </summary>
public sealed class WaiverStanding
{
    /// <summary>
    /// Gets or sets the document.
    /// </summary>
    public WaiverDocument Document { get; init; }

    /// <summary>
    /// Gets or sets where the person stands.
    /// </summary>
    public WaiverStandingState State { get; init; }

    /// <summary>
    /// Gets or sets why the person must sign again, with <see cref="WaiverStandingState.SignAgain"/>.
    /// </summary>
    public WaiverSignAgainReason SignAgainReason { get; init; }

    /// <summary>
    /// Gets or sets the signature that counts, or the last one given when the person must sign again; <see langword="null"/>
    /// when they never signed.
    /// </summary>
    public WaiverSignature Signature { get; init; }

    /// <summary>
    /// Gets or sets when the signature stops counting, in UTC, or <see langword="null"/> when it counts until a new version
    /// asks for a new one.
    /// </summary>
    public DateTime? ValidUntilUtc { get; init; }

    /// <summary>
    /// Gets whether the person's signature counts.
    /// </summary>
    public bool IsSigned
        => State == WaiverStandingState.Signed;
}
