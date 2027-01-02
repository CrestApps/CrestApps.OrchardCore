using CrestApps.OrchardCore.Learning.Moodle.Core.Records;

namespace CrestApps.OrchardCore.Learning.Moodle.Moves.Competencies;

/// <summary>
/// The templates of learning plans by their id.
/// </summary>
internal static class MoodlePlanTemplates
{
    /// <summary>
    /// Gets the templates.
    /// </summary>
    /// <param name="source">What is moved.</param>
    /// <returns>The templates.</returns>
    public static Task<IReadOnlyDictionary<string, MoodlePlanTemplate>> GetAsync(IMoodleRecordSource source)
        => source.RememberAsync(nameof(MoodlePlanTemplates), ReadAsync);

    private static async Task<IReadOnlyDictionary<string, MoodlePlanTemplate>> ReadAsync(IMoodleRecordSource source)
    {
        var competencies = await MoodleCompetencies.GetAsync(source);
        var courses = (await ListAsync(source, MoodleTables.CourseCompetencies)).ToLookup(row => row.Get("competencyid") ?? string.Empty, row => row.Get("courseid"), StringComparer.Ordinal);
        var links = (await ListAsync(source, MoodleTables.PlanTemplateCompetencies)).ToLookup(row => row.Get("templateid") ?? string.Empty, StringComparer.Ordinal);

        return (await ListAsync(source, MoodleTables.PlanTemplates)).ToDictionary(
            template => template.Id,
            template => new MoodlePlanTemplate(
                string.IsNullOrWhiteSpace(template.Get("shortname")) ? template.Id : template.Get("shortname").Trim(),
                [
                    .. links[template.Id]
                        .OrderBy(link => link.GetNumber("sortorder"))
                        .Select(link => link.Get("competencyid") ?? string.Empty)
                        .Select(id => (competencies.GetValueOrDefault(id)?.Name ?? id, (IReadOnlyList<string>)[.. courses[id].Where(courseId => !string.IsNullOrEmpty(courseId)).Distinct(StringComparer.Ordinal)])),
                ]),
            StringComparer.Ordinal);
    }

    private static async Task<List<MoodleRecord>> ListAsync(IMoodleRecordSource source, string table)
    {
        var records = new List<MoodleRecord>();

        if (source.Tables.Contains(table))
        {
            await foreach (var record in source.ReadAsync(table))
            {
                records.Add(record);
            }
        }

        return records;
    }
}
