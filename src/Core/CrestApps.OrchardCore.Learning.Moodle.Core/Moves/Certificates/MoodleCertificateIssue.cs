namespace CrestApps.OrchardCore.Learning.Moodle.Core.Moves.Certificates;

/// <summary>
/// A certificate or badge a person received in Moodle.
/// </summary>
public sealed class MoodleCertificateIssue
{
    /// <summary>
    /// Gets the id of the certificate activity or badge.
    /// </summary>
    public string TypeId { get; init; }

    /// <summary>
    /// Gets the code it is checked by.
    /// </summary>
    public string Code { get; init; }

    /// <summary>
    /// Gets when it was given.
    /// </summary>
    public DateTime? IssuedUtc { get; init; }

    /// <summary>
    /// Gets when it ends, or <see langword="null"/> when Moodle doesn't say.
    /// </summary>
    public DateTime? ExpiresUtc { get; init; }

    /// <summary>
    /// Gets when it was withdrawn, or <see langword="null"/>.
    /// </summary>
    public DateTime? RevokedUtc { get; init; }

    /// <summary>
    /// Gets the hash of the PDF Moodle kept, or <see langword="null"/> when it makes a new one for every download.
    /// </summary>
    public string DocumentHash { get; init; }

    /// <summary>
    /// Gets the name of that file.
    /// </summary>
    public string DocumentName { get; init; }
}
