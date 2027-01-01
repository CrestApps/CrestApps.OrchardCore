using System.Globalization;
using System.Text.Json.Nodes;

namespace CrestApps.OrchardCore.Tests.Learning.Moodle;

/// <summary>
/// What the test lab's Moodle sites hold, read from Moodle's own tables when they were seeded
/// (<c>tests/moodle-lab/expected.json</c>). It is the same for every version.
/// </summary>
internal static class MoodleLabAnswers
{
    private static readonly Lazy<JsonObject> _answers = new(() => (JsonObject)JsonNode.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "moodle-lab", "expected.json"))));

    /// <summary>
    /// The rows of a list as lines of the columns asked for, sorted.
    /// </summary>
    /// <param name="list">The name of the list.</param>
    /// <param name="columns">The columns.</param>
    /// <returns>The lines.</returns>
    public static List<string> Lines(string list, params string[] columns)
        => Lines(Rows(list), columns);

    /// <summary>
    /// Rows as lines of the columns asked for, sorted.
    /// </summary>
    public static List<string> Lines(IEnumerable<JsonObject> rows, params string[] columns)
        => [.. rows.Select(row => Line(columns.Select(column => row[column]?.ToString()))).Order(StringComparer.Ordinal)];

    /// <summary>
    /// The rows of a list.
    /// </summary>
    public static IEnumerable<JsonObject> Rows(string list)
        => _answers.Value[list].AsArray().Select(row => row.AsObject());

    /// <summary>
    /// A line of values.
    /// </summary>
    public static string Line(IEnumerable<string> values)
        => string.Join(" | ", values.Select(value => string.IsNullOrEmpty(value) ? "-" : value));

    /// <summary>
    /// A time as the answers write it.
    /// </summary>
    public static string Time(DateTime? utc)
        => utc?.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture);

    /// <summary>
    /// A number as the answers write it: without the zeros at its end.
    /// </summary>
    public static string Number(decimal? number)
        => number?.ToString("0.#####", CultureInfo.InvariantCulture);
}
