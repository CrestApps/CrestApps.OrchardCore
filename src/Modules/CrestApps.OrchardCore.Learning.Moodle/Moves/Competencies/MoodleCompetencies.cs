using CrestApps.OrchardCore.Learning.Moodle.Core.Records;

namespace CrestApps.OrchardCore.Learning.Moodle.Moves.Competencies;

/// <summary>
/// The competencies of a site by their id. A course backup has none: it names competencies by their number alone.
/// </summary>
internal static class MoodleCompetencies
{
    private const int MaxNameLength = 240;

    /// <summary>
    /// Gets the competencies.
    /// </summary>
    /// <param name="source">What is moved.</param>
    /// <returns>The competencies.</returns>
    public static Task<IReadOnlyDictionary<string, MoodleCompetencyInfo>> GetAsync(IMoodleRecordSource source)
        => source.RememberAsync(nameof(MoodleCompetencies), ReadAsync);

    private static async Task<IReadOnlyDictionary<string, MoodleCompetencyInfo>> ReadAsync(IMoodleRecordSource source)
    {
        var frameworks = new Dictionary<string, string>(StringComparer.Ordinal);
        var records = new Dictionary<string, MoodleRecord>(StringComparer.Ordinal);

        if (source.Tables.Contains(MoodleTables.CompetencyFrameworks))
        {
            await foreach (var framework in source.ReadAsync(MoodleTables.CompetencyFrameworks))
            {
                frameworks[framework.Id] = Name(framework);
            }
        }

        if (source.Tables.Contains(MoodleTables.Competencies))
        {
            await foreach (var competency in source.ReadAsync(MoodleTables.Competencies))
            {
                records[competency.Id] = competency;
            }
        }

        return records.ToDictionary(
            pair => pair.Key,
            pair => new MoodleCompetencyInfo(
                Name(pair.Value),
                frameworks.GetValueOrDefault(pair.Value.Get("competencyframeworkid") ?? string.Empty),
                records.TryGetValue(pair.Value.Get("parentid") ?? string.Empty, out var parent) ? Name(parent) : null),
            StringComparer.Ordinal);
    }

    private static string Name(MoodleRecord record)
    {
        var name = new[] { record.Get("shortname"), record.Get("idnumber") }.FirstOrDefault(name => !string.IsNullOrWhiteSpace(name))?.Trim() ?? record.Id;

        return name.Length <= MaxNameLength ? name : name[..MaxNameLength].TrimEnd();
    }
}
