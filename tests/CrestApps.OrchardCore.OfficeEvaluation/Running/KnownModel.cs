namespace CrestApps.OrchardCore.OfficeEvaluation.Running;

/// <summary>
/// What is known of one of the models a provider has.
/// </summary>
public sealed record KnownModel
{
    /// <summary>
    /// Gets the exact ids the provider may answer with.
    /// </summary>
    public required IReadOnlyList<string> AnswersAs { get; init; }

    /// <summary>
    /// Gets the US dollars for a million input tokens.
    /// </summary>
    public required decimal InputPrice { get; init; }

    /// <summary>
    /// Gets the US dollars for a million input tokens the provider had in its cache.
    /// </summary>
    public required decimal CachedInputPrice { get; init; }

    /// <summary>
    /// Gets the US dollars for a million output tokens.
    /// </summary>
    public required decimal OutputPrice { get; init; }
}
