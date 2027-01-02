using System.Text.Json.Serialization;
using CrestApps.OrchardCore.Learning.Moodle.Core.Records;
using Microsoft.Extensions.Localization;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.Learning.Moodle.Core.Moves;

/// <summary>
/// Asks the questions about one kind of thing, such as the roles.
/// </summary>
public interface IMoodleMappingSection
{
    /// <summary>
    /// Gets its name, which is part of its address.
    /// </summary>
    string Name { get; }

    /// <summary>
    /// Gets its title.
    /// </summary>
    [JsonIgnore]
    LocalizationSource Title { get; }

    /// <summary>
    /// Gets what its questions are for.
    /// </summary>
    LocalizedString Description { get; }

    /// <summary>
    /// Gets its place on the page.
    /// </summary>
    int Order { get; }

    /// <summary>
    /// Makes the questions from what the source has.
    /// </summary>
    /// <param name="source">The source.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The questions, or none when the source has nothing to ask about.</returns>
    Task<IReadOnlyList<MoodleMappingQuestion>> GetQuestionsAsync(IMoodleRecordSource source, CancellationToken cancellationToken = default);
}
