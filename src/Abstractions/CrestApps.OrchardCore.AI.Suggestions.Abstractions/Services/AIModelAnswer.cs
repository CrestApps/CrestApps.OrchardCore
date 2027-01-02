namespace CrestApps.OrchardCore.AI.Suggestions.Services;

/// <summary>
/// What a model answered.
/// </summary>
/// <param name="Text">The answer.</param>
/// <param name="Model">The model (deployment) that answered.</param>
public sealed record AIModelAnswer(string Text, string Model)
{
    /// <summary>
    /// Gets why there is no answer, in words the person who asked may read, or <see langword="null"/>.
    /// </summary>
    public string Error { get; init; }
}
