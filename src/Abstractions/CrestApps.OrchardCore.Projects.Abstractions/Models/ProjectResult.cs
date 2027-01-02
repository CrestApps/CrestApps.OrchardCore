namespace CrestApps.OrchardCore.Projects.Models;

/// <summary>
/// What a project command did: the record as it is now, or why it was refused.
/// </summary>
/// <typeparam name="T">The record.</typeparam>
public sealed class ProjectResult<T>
    where T : class
{
    /// <summary>
    /// Gets the record, when the command succeeded.
    /// </summary>
    public T Value { get; init; }

    /// <summary>
    /// Gets why the command was refused; empty when it succeeded.
    /// </summary>
    public IReadOnlyList<string> Errors { get; init; } = [];

    /// <summary>
    /// Gets the value the command was refused for, such as <c>Status</c> for a move the project can't make, or
    /// <see langword="null"/>.
    /// </summary>
    public string Field { get; init; }

    /// <summary>
    /// Gets the warnings of a command that succeeded, such as a pin that conflicts.
    /// </summary>
    public IReadOnlyList<string> Warnings { get; init; } = [];

    /// <summary>
    /// Gets whether the command succeeded.
    /// </summary>
    public bool Succeeded => Errors.Count == 0 && Value is not null;

    /// <summary>
    /// A command that succeeded.
    /// </summary>
    /// <param name="value">The record.</param>
    /// <param name="warnings">The warnings.</param>
    /// <returns>The result.</returns>
    public static ProjectResult<T> Success(T value, IReadOnlyList<string> warnings = null)
        => new() { Value = value, Warnings = warnings ?? [] };

    /// <summary>
    /// A command that was refused.
    /// </summary>
    /// <param name="errors">Why.</param>
    /// <returns>The result.</returns>
    public static ProjectResult<T> Failure(params string[] errors)
        => new() { Errors = errors };
}
