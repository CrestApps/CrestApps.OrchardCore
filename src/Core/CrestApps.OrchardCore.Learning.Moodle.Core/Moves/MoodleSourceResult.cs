namespace CrestApps.OrchardCore.Learning.Moodle.Core.Moves;

/// <summary>
/// The outcome of a change to a source.
/// </summary>
public sealed class MoodleSourceResult
{
    /// <summary>
    /// Gets why it was refused, one of <see cref="MoodleSourceErrors"/> or <see cref="MoodleBackupErrors"/>, or
    /// <see langword="null"/>.
    /// </summary>
    public string Error { get; init; }

    /// <summary>
    /// Gets what the refusal is about.
    /// </summary>
    public string ErrorDetail { get; init; }

    /// <summary>
    /// Gets the backup that was added.
    /// </summary>
    public MoodleSourceFile File { get; init; }

    /// <summary>
    /// Gets whether the change was made.
    /// </summary>
    public bool Succeeded
        => Error is null;
}
