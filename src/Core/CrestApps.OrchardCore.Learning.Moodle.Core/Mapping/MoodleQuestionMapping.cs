using CrestApps.OrchardCore.Surveys.Core.Qti;

namespace CrestApps.OrchardCore.Learning.Moodle.Core;

/// <summary>
/// A Moodle question as a question of the site, or why it is not one.
/// </summary>
/// <param name="Item">The item: the question when it maps, and its identifier, title and source file either way.</param>
/// <param name="Refusal">Why it does not map, one of <see cref="MoodleQuestionRefusals"/>, or <see langword="null"/>.</param>
/// <param name="Detail">What the refusal is about, such as the question type.</param>
public sealed record MoodleQuestionMapping(QtiItem Item, string Refusal, string Detail)
{
    /// <summary>
    /// Gets an answer Moodle gives part of the points, which the site's question type can't, or <see langword="null"/>.
    /// </summary>
    public string PartlyRight { get; init; }
}
