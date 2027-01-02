using System.Text.Json.Serialization;
using CrestApps.OrchardCore.Learning.Moodle.Core.Moves;
using CrestApps.OrchardCore.Learning.Moodle.Core.Records;
using Microsoft.Extensions.Localization;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.Learning.Moodle.Moves.People;

/// <summary>
/// Asks where what people filled in about themselves goes.
/// </summary>
internal sealed class MoodleProfileSection : IMoodleMappingSection
{
    private readonly MoodleProfileTargets _targets;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="MoodleProfileSection"/> class.
    /// </summary>
    /// <param name="targets">The fields of the users here.</param>
    /// <param name="stringLocalizer">The localizer.</param>
    public MoodleProfileSection(MoodleProfileTargets targets, IStringLocalizer<MoodleProfileSection> stringLocalizer)
    {
        _targets = targets;
        S = stringLocalizer;
    }

    /// <inheritdoc />
    public string Name => "profile";

    /// <inheritdoc />
    [JsonIgnore]
    public LocalizationSource Title => LocalizationSource.Create<MoodleProfileSection>("Profile fields");

    /// <inheritdoc />
    public LocalizedString Description
        => S["Fields of your users are those of the content types with the stereotype 'CustomUserSettings'. Add the ones you miss first, then come back."];

    /// <inheritdoc />
    public int Order => 110;

    /// <inheritdoc />
    public async Task<IReadOnlyList<MoodleMappingQuestion>> GetQuestionsAsync(IMoodleRecordSource source, CancellationToken cancellationToken = default)
    {
        var people = await MoodlePeople.GetAsync(source);
        var used = people.All
            .Where(person => person.IsUsable)
            .SelectMany(person => people.GetValues(person.Id))
            .GroupBy(value => value.Question, StringComparer.Ordinal)
            .OrderBy(group => group.Key, StringComparer.Ordinal)
            .ToList();

        if (used.Count == 0)
        {
            return [];
        }

        var targets = await _targets.ListAsync();
        var options = targets
            .Select(target => new MoodleMappingOption(target.Value, target.Title))
            .Prepend(new MoodleMappingOption(MoodlePeopleAnswers.None, S["Leave it out"]))
            .ToList();

        return [.. used.Select(group => new MoodleMappingQuestion(group.Key, Describe(group.First()))
        {
            Count = group.Count(),
            Options = options,
            Suggestion = Suggest(group.First(), targets),
        })];
    }

    private static string Suggest(MoodleProfileValue field, IReadOnlyList<MoodleProfileTarget> targets)
    {
        if (field.DataType is null && field.Name is "phone1" or "phone2")
        {
            return MoodleProfileTarget.Phone;
        }

        var name = Simplify(field.Name);
        var target = targets.FirstOrDefault(target => target.Type is not null && Simplify(target.Field) == name);

        return target?.Value ?? MoodlePeopleAnswers.None;
    }

    private static string Simplify(string name)
        => string.Concat(name.Where(char.IsLetterOrDigit)).ToUpperInvariant();

    private string Describe(MoodleProfileValue field)
        => field.DataType is not null
            ? S["The field '{0}' of your Moodle site", field.Name]
            : field.Name switch
            {
                "phone1" => S["Phone"],
                "phone2" => S["Mobile phone"],
                "idnumber" => S["ID number"],
                "institution" => S["Institution"],
                "department" => S["Department"],
                "address" => S["Address"],
                "city" => S["City"],
                _ => S["Country"],
            };
}
