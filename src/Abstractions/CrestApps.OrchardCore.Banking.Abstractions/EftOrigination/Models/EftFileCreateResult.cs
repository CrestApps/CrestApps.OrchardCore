namespace CrestApps.OrchardCore.Banking.EftOrigination.Models;

/// <summary>
/// A file that was made, or why it was not.
/// </summary>
public sealed class EftFileCreateResult
{
    /// <summary>
    /// Gets or sets the file.
    /// </summary>
    public EftFile File { get; set; }

    /// <summary>
    /// Gets the reference of each payment, by the id of the record it belongs to.
    /// </summary>
    public IDictionary<string, string> References { get; } = new Dictionary<string, string>(StringComparer.Ordinal);

    /// <summary>
    /// Gets or sets what is wrong.
    /// </summary>
    public IReadOnlyList<string> Errors { get; set; } = [];

    /// <summary>
    /// Gets a value indicating whether the file was made.
    /// </summary>
    public bool Succeeded => Errors.Count == 0 && File is not null;

    /// <summary>
    /// Describes a file that was not made.
    /// </summary>
    /// <param name="errors">Why.</param>
    /// <returns>The result.</returns>
    public static EftFileCreateResult Failed(params IReadOnlyList<string> errors)
        => new() { Errors = errors };
}
