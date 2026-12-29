namespace CrestApps.OrchardCore.ThemeDesigner.Services;

/// <summary>
/// The outcome of a change to an appearance profile.
/// </summary>
public sealed class ThemeDesignResult
{
    private static readonly ThemeDesignResult _success = new([]);

    private ThemeDesignResult(IReadOnlyList<string> errors)
    {
        Errors = errors;
    }

    /// <summary>
    /// Gets whether the change was made.
    /// </summary>
    public bool Succeeded => Errors.Count == 0;

    /// <summary>
    /// Gets why the change was not made.
    /// </summary>
    public IReadOnlyList<string> Errors { get; }

    /// <summary>
    /// Gets what the person should know about a change that was made.
    /// </summary>
    public IReadOnlyList<string> Warnings { get; private init; } = [];

    /// <summary>
    /// Gets the identifier of the profile or item the change was made to, when there is one.
    /// </summary>
    public string Id { get; private init; }

    /// <summary>
    /// Gets whether the change was not made because someone changed the same thing since it was opened.
    /// </summary>
    public bool IsConflict { get; private init; }

    /// <summary>
    /// Gets a result for a change that was made.
    /// </summary>
    public static ThemeDesignResult Success()
        => _success;

    /// <summary>
    /// Gets a result for a change that was made.
    /// </summary>
    /// <param name="id">The identifier of the profile or item.</param>
    public static ThemeDesignResult Success(string id)
        => new([]) { Id = id };

    /// <summary>
    /// Gets the same result with what the person should know about the change.
    /// </summary>
    /// <param name="warnings">What they should know, or nothing.</param>
    public ThemeDesignResult WithWarnings(IReadOnlyList<string> warnings)
        => new(Errors) { Id = Id, IsConflict = IsConflict, Warnings = warnings ?? [] };

    /// <summary>
    /// Gets a result for a change that was not made, because someone changed the same thing since it was opened.
    /// </summary>
    /// <param name="error">Who changed it.</param>
    public static ThemeDesignResult Conflict(string error)
        => new([error]) { IsConflict = true };

    /// <summary>
    /// Gets a result for a change that was not made.
    /// </summary>
    /// <param name="errors">Why the change was not made.</param>
    public static ThemeDesignResult Failed(params IEnumerable<string> errors)
    {
        var list = errors?.Where(error => !string.IsNullOrWhiteSpace(error)).ToArray() ?? [];

        return list.Length == 0
            ? new ThemeDesignResult(["The change could not be made."])
            : new ThemeDesignResult(list);
    }
}
