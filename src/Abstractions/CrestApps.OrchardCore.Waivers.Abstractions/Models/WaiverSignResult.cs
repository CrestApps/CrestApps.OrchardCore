using System.ComponentModel.DataAnnotations;

namespace CrestApps.OrchardCore.Waivers.Models;

/// <summary>
/// The result of recording a signature.
/// </summary>
public sealed class WaiverSignResult
{
    /// <summary>
    /// Gets or sets the signature recorded, or <see langword="null"/> when it was refused.
    /// </summary>
    public WaiverSignature Signature { get; init; }

    /// <summary>
    /// Gets or sets why it was refused, each with the name of the field it is about.
    /// </summary>
    public IReadOnlyList<ValidationResult> Errors { get; init; } = [];

    /// <summary>
    /// Gets whether the signature was recorded.
    /// </summary>
    public bool Succeeded
        => Signature is not null;
}
