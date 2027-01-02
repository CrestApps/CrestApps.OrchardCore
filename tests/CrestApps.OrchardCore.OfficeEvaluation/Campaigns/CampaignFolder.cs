using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using CrestApps.OrchardCore.OfficeEvaluation.Results;

namespace CrestApps.OrchardCore.OfficeEvaluation.Campaigns;

/// <summary>
/// The folder with the results of a campaign: <c>campaign.json</c> and a file for each run. A file is there when its run is
/// finished, so a campaign that was stopped goes on with the runs that have none, and with those that were invalid.
/// </summary>
/// <param name="path">The folder.</param>
public sealed class CampaignFolder(string path)
{
    /// <summary>
    /// How everything of a campaign is written.
    /// </summary>
    internal static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase, allowIntegerValues: false) },
    };

    private string DescriptionPath => Path.Combine(path, "campaign.json");

    private string RunsPath => Path.Combine(path, "runs");

    /// <summary>
    /// Starts a campaign in the folder, or goes on with the one that is in it.
    /// </summary>
    /// <param name="description">What the campaign is about.</param>
    /// <exception cref="InvalidOperationException">The folder has another campaign.</exception>
    public void Open(CampaignDescription description)
    {
        ArgumentNullException.ThrowIfNull(description);

        Directory.CreateDirectory(RunsPath);

        if (!File.Exists(DescriptionPath))
        {
            Write(DescriptionPath, description);

            return;
        }

        var wanted = JsonSerializer.SerializeToNode(description, JsonOptions).AsObject();
        var known = JsonNode.Parse(File.ReadAllText(DescriptionPath)).AsObject();
        var different = wanted.Select(property => property.Key).Union(known.Select(property => property.Key), StringComparer.Ordinal).Where(name => !JsonNode.DeepEquals(wanted[name], known[name])).ToList();

        if (different.Count > 0)
        {
            throw new InvalidOperationException($"The folder '{path}' has the runs of another campaign. What is different: {string.Join(", ", different)}.");
        }
    }

    /// <summary>
    /// Reads what the campaign is about.
    /// </summary>
    /// <returns>The description.</returns>
    public CampaignDescription ReadDescription()
        => JsonSerializer.Deserialize<CampaignDescription>(File.ReadAllText(DescriptionPath), JsonOptions);

    /// <summary>
    /// Reads the finished runs, by task and number.
    /// </summary>
    /// <returns>The runs.</returns>
    public IReadOnlyList<TaskRunRecord> ReadRuns()
        => [.. Read("*.json").OrderBy(run => run.Task, StringComparer.Ordinal).ThenBy(run => run.Number)];

    /// <summary>
    /// Reads the runs that were invalid, or stopped in the middle, and were done again.
    /// </summary>
    /// <returns>The runs.</returns>
    public IReadOnlyList<TaskRunRecord> ReadRepeatedRuns()
        => [.. Read("*.repeated")];

    /// <summary>
    /// Adds up the runs that are in the folder.
    /// </summary>
    /// <returns>The result.</returns>
    public CampaignResult ReadResult()
        => CampaignResult.Create(ReadDescription(), ReadRuns(), ReadRepeatedRuns());

    /// <summary>
    /// Writes <c>result.json</c>, <c>report.md</c> and <c>report.html</c>, over the ones that are there.
    /// </summary>
    /// <param name="result">What the campaign came to.</param>
    /// <param name="comparison">What changed since another one, or <see langword="null"/>.</param>
    public void WriteReport(CampaignResult result, CampaignComparison comparison = null)
    {
        ArgumentNullException.ThrowIfNull(result);

        var report = new CampaignReport(result, comparison);

        Write(Path.Combine(path, "result.json"), new { Result = result, ComparedWithBefore = comparison });
        WriteText(Path.Combine(path, "report.md"), report.ToMarkdown());
        WriteText(Path.Combine(path, "report.html"), report.ToHtml());
    }

    /// <summary>
    /// Keeps a finished run.
    /// </summary>
    /// <param name="run">The run.</param>
    public void Add(TaskRunRecord run)
    {
        ArgumentNullException.ThrowIfNull(run);

        Write(GetPath(run, "json"), run);
    }

    /// <summary>
    /// Keeps an invalid or stopped run that is done again, beside the earlier ones.
    /// </summary>
    /// <param name="run">The run.</param>
    public void AddRepeated(TaskRunRecord run)
    {
        ArgumentNullException.ThrowIfNull(run);

        var tries = 1;

        while (File.Exists(GetPath(run, GetExtension(tries))))
        {
            tries++;
        }

        Write(GetPath(run, GetExtension(tries)), run);
        File.Delete(GetPath(run, "json"));

        static string GetExtension(int number)
            => string.Create(CultureInfo.InvariantCulture, $"{number}.repeated");
    }

    /// <summary>
    /// Returns the hash of something as it is written.
    /// </summary>
    internal static string ComputeHash<T>(T value)
        => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(value, JsonOptions))));

    private IEnumerable<TaskRunRecord> Read(string pattern)
        => Directory.Exists(RunsPath) ? Directory.EnumerateFiles(RunsPath, pattern).Select(file => JsonSerializer.Deserialize<TaskRunRecord>(File.ReadAllText(file), JsonOptions)) : [];

    private string GetPath(TaskRunRecord run, string extension)
        => Path.Combine(RunsPath, string.Create(CultureInfo.InvariantCulture, $"{run.Task}.{run.Number}.{extension}"));

    // A file that is only half written when the campaign is stopped never gets its name.
    private static void Write<T>(string file, T value)
        => WriteText(file, JsonSerializer.Serialize(value, JsonOptions));

    private static void WriteText(string file, string text)
    {
        var temporary = file + ".tmp";
        File.WriteAllText(temporary, text);
        File.Move(temporary, file, overwrite: true);
    }
}
