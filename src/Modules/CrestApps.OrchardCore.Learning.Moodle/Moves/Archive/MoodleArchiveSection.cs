using System.Text.Json.Serialization;
using CrestApps.OrchardCore.Learning.Moodle.Core.Moves;
using CrestApps.OrchardCore.Learning.Moodle.Core.Records;
using Microsoft.Extensions.Localization;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.Learning.Moodle.Moves.Archive;

/// <summary>
/// Asks whether what has no place here is kept to be read.
/// </summary>
internal sealed class MoodleArchiveSection : IMoodleMappingSection
{
    private readonly IEnumerable<IMoodleArchiveReader> _readers;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="MoodleArchiveSection"/> class.
    /// </summary>
    /// <param name="readers">Read what goes to the archive.</param>
    /// <param name="stringLocalizer">The localizer.</param>
    public MoodleArchiveSection(
        IEnumerable<IMoodleArchiveReader> readers,
        IStringLocalizer<MoodleArchiveSection> stringLocalizer)
    {
        _readers = readers;
        S = stringLocalizer;
    }

    /// <inheritdoc />
    public string Name => "archive";

    /// <inheritdoc />
    [JsonIgnore]
    public LocalizationSource Title => LocalizationSource.Create<MoodleArchiveSection>("Moodle archive");

    /// <inheritdoc />
    public LocalizedString Description
        => S["Some things of a Moodle course have no place in a course here. The archive keeps them to be read by the people who teach the course. Learners don't see it."];

    /// <inheritdoc />
    public int Order => 800;

    /// <inheritdoc />
    public async Task<IReadOnlyList<MoodleMappingQuestion>> GetQuestionsAsync(IMoodleRecordSource source, CancellationToken cancellationToken = default)
    {
        var count = 0;

        foreach (var reader in _readers.Where(reader => reader.CanRead(source)))
        {
            await foreach (var _ in reader.ReadAsync(source, cancellationToken))
            {
                count++;
            }
        }

        return count == 0
            ? []
            :
            [
                new MoodleMappingQuestion(MoodleArchiveAnswers.Archive, S["Forum topics, glossaries, wikis, databases, books, lessons and folders"])
                {
                    Detail = S["Each keeps who wrote it, when, and its files."],
                    Count = count,
                    Options =
                    [
                        new MoodleMappingOption(MoodleArchiveAnswers.Keep, S["Keep them in the archive"]),
                        new MoodleMappingOption(MoodleArchiveAnswers.None, S["Leave them out"]),
                    ],
                    Suggestion = MoodleArchiveAnswers.Keep,
                },
            ];
    }
}
