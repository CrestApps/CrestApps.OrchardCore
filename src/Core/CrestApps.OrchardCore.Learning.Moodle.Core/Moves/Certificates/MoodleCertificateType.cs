namespace CrestApps.OrchardCore.Learning.Moodle.Core.Moves.Certificates;

/// <summary>
/// A certificate activity or a badge of a Moodle site: what people can receive.
/// </summary>
public sealed class MoodleCertificateType
{
    /// <summary>
    /// Gets the name.
    /// </summary>
    public string Name { get; init; }

    /// <summary>
    /// Gets what it stands for, as HTML or text.
    /// </summary>
    public string Description { get; init; }

    /// <summary>
    /// Gets who issues it, when Moodle says so.
    /// </summary>
    public string Issuer { get; init; }

    /// <summary>
    /// Gets the course it belongs to, or <see langword="null"/> for one of the whole site.
    /// </summary>
    public string CourseId { get; init; }

    /// <summary>
    /// Gets for how many months it is valid, or <see langword="null"/> when it doesn't say.
    /// </summary>
    public int? ValidityMonths { get; init; }
}
