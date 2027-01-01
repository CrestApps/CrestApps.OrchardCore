using System.Text.Json;
using System.Text.Json.Serialization;

namespace CrestApps.OrchardCore.Learning.Moodle.Core.Moves;

/// <summary>
/// Saved answers as a file, to take them to another site.
/// </summary>
public sealed class MoodleAnswersFile
{
    private const string FormatName = "moodle-move-answers";
    private const int MaximumAnswers = 20_000;
    private const int MaximumLength = 400;

    /// <summary>
    /// Gets how the file is written.
    /// </summary>
    [JsonIgnore]
    public static JsonSerializerOptions SerializerOptions { get; } = new(JsonSerializerDefaults.Web) { WriteIndented = true };

    /// <summary>
    /// Gets or sets the format.
    /// </summary>
    public string Format { get; set; } = FormatName;

    /// <summary>
    /// Gets or sets the key of the Moodle site the answers are for.
    /// </summary>
    public string SiteKey { get; set; }

    /// <summary>
    /// Gets or sets the answers by the key of their question.
    /// </summary>
    public IDictionary<string, string> Answers { get; set; } = new Dictionary<string, string>(StringComparer.Ordinal);

    /// <summary>
    /// Reads answers.
    /// </summary>
    /// <param name="stream">The file.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The answers, or <see langword="null"/> when the file has none.</returns>
    public static async Task<MoodleAnswersFile> ReadAsync(Stream stream, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(stream);

        try
        {
            var file = await JsonSerializer.DeserializeAsync<MoodleAnswersFile>(stream, SerializerOptions, cancellationToken);

            return file is { Format: FormatName, SiteKey.Length: > 0, Answers.Count: > 0 and <= MaximumAnswers }
                && file.Answers.All(pair => pair.Key.Length is > 0 and <= MaximumLength && pair.Value is { Length: > 0 and <= MaximumLength })
                    ? file
                    : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
