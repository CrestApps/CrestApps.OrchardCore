namespace CrestApps.OrchardCore.TimeTracker.Models;

/// <summary>
/// The outcome of a command on a time approval.
/// </summary>
public sealed class TimeApprovalResult
{
    /// <summary>
    /// Gets or sets the approval as it is now.
    /// </summary>
    public TimeApproval Approval { get; set; }

    /// <summary>
    /// Gets or sets why the command was refused: one of <see cref="TimeApprovalErrors"/>, or <see langword="null"/>.
    /// </summary>
    public string Code { get; set; }

    /// <summary>
    /// Gets or sets what stopped the command, for people.
    /// </summary>
    public IReadOnlyList<string> Errors { get; set; } = [];

    /// <summary>
    /// Gets whether the command was carried out.
    /// </summary>
    public bool Succeeded => Errors.Count == 0;

    /// <summary>
    /// Makes a refused result.
    /// </summary>
    /// <param name="code">Why, one of <see cref="TimeApprovalErrors"/>.</param>
    /// <param name="error">Why, for people.</param>
    /// <param name="approval">The approval, if there is one.</param>
    /// <returns>The result.</returns>
    public static TimeApprovalResult Fail(string code, string error, TimeApproval approval = null)
        => new() { Code = code, Errors = [error], Approval = approval };
}
