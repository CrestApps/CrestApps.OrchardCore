namespace CrestApps.OrchardCore.Banking.EftOrigination.Models;

/// <summary>
/// A written file, or what keeps it from being written.
/// </summary>
public sealed class EftFile
{
    /// <summary>
    /// Gets or sets the file.
    /// </summary>
    public byte[] Content { get; set; }

    /// <summary>
    /// Gets or sets its name.
    /// </summary>
    public string FileName { get; set; }

    /// <summary>
    /// Gets or sets its content type.
    /// </summary>
    public string ContentType { get; set; } = "text/plain";

    /// <summary>
    /// Gets or sets what is wrong.
    /// </summary>
    public IReadOnlyList<string> Errors { get; set; } = [];

    /// <summary>
    /// Gets a value indicating whether the file was written.
    /// </summary>
    public bool Succeeded => Errors.Count == 0 && Content is not null;

    /// <summary>
    /// Describes a file that was not written.
    /// </summary>
    /// <param name="errors">Why.</param>
    /// <returns>The result.</returns>
    public static EftFile Failed(params IReadOnlyList<string> errors)
        => new() { Errors = errors };
}
