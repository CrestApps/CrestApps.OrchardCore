using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using CrestApps.OrchardCore.OfficeEvaluation.Grading;
using CrestApps.OrchardCore.ReferenceCompany;

namespace CrestApps.OrchardCore.OfficeEvaluation.Tasks;

/// <summary>
/// The tasks of a folder, one JSON file each, with the rules of <c>rules.json</c>.
/// </summary>
public sealed partial class OfficeTaskSet
{
    private const string RulesFileName = "rules.json";

    private static readonly JsonSerializerOptions _options = new(JsonSerializerDefaults.Web)
    {
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        RespectRequiredConstructorParameters = true,
        NumberHandling = JsonNumberHandling.Strict,
        ReadCommentHandling = JsonCommentHandling.Skip,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase, allowIntegerValues: false) },
    };

    /// <summary>
    /// Makes a set of tasks that were read or made up elsewhere.
    /// </summary>
    /// <param name="tasks">The tasks.</param>
    /// <param name="rules">What is the same for every task.</param>
    public OfficeTaskSet(IReadOnlyList<OfficeTask> tasks, GradingRules rules)
    {
        Tasks = tasks;
        Rules = rules;
    }

    /// <summary>
    /// Gets the folder of the development tasks.
    /// </summary>
    public static string DevelopmentFolder => Path.Combine(AppContext.BaseDirectory, "office-tasks");

    /// <summary>
    /// Gets the tasks, by their id.
    /// </summary>
    public IReadOnlyList<OfficeTask> Tasks { get; }

    /// <summary>
    /// Gets what is the same for every task.
    /// </summary>
    public GradingRules Rules { get; }

    /// <summary>
    /// Reads the tasks of a folder and the folders in it. A file that can't be right is an error.
    /// </summary>
    /// <param name="folder">The folder, or <see langword="null"/> for the development tasks.</param>
    /// <returns>The tasks.</returns>
    public static OfficeTaskSet Load(string folder = null)
    {
        folder ??= DevelopmentFolder;

        var rules = Read<GradingRules>(Path.Combine(folder, RulesFileName));
        var tasks = Directory.EnumerateFiles(folder, "*.json", SearchOption.AllDirectories)
            .Where(path => Path.GetFileName(path) != RulesFileName)
            .Select(path => (Path: path, Task: Read<OfficeTask>(path)))
            .OrderBy(entry => entry.Task.Id, StringComparer.Ordinal)
            .ToList();

        foreach (var (path, task) in tasks)
        {
            if (Path.GetFileNameWithoutExtension(path) != task.Id)
            {
                throw new InvalidOperationException($"The task '{task.Id}' is in the file '{path}', which has another name.");
            }

            Validate(task);
        }

        return new OfficeTaskSet([.. tasks.Select(entry => entry.Task)], rules);
    }

    /// <summary>
    /// Gets a task by its id.
    /// </summary>
    /// <param name="id">The id.</param>
    /// <returns>The task.</returns>
    public OfficeTask Find(string id)
        => Tasks.FirstOrDefault(task => task.Id == id) ?? throw new InvalidOperationException($"There is no task '{id}'.");

    private static T Read<T>(string path)
    {
        try
        {
            var json = JsonNode.Parse(File.ReadAllText(path), documentOptions: new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip });

            return WithIds(json).Deserialize<T>(_options);
        }
        catch (JsonException exception)
        {
            throw new InvalidOperationException($"The file '{path}' can't be read: {exception.Message}", exception);
        }
    }

    // Puts the ids of records where their kind and key are.
    private static JsonNode WithIds(JsonNode node)
        => node switch
        {
            JsonObject value => new JsonObject(value.Select(property => KeyValuePair.Create(ReplaceIds(property.Key), WithIds(property.Value)))),
            JsonArray list => new JsonArray([.. list.Select(WithIds)]),
            JsonValue text when text.GetValueKind() == JsonValueKind.String => JsonValue.Create(ReplaceIds(text.GetValue<string>())),
            _ => node?.DeepClone(),
        };

    private static string ReplaceIds(string text)
        => RecordReference().Replace(text, match => match.Groups["kind"].Value == "kept" ? match.Value : ReferenceId.For(match.Groups["kind"].Value, match.Groups["key"].Value));

    private static void Validate(OfficeTask task)
    {
        Require(TaskFamilies.All.Contains(task.Family), $"has no family '{task.Family}'");
        Require(task.Solutions.Count > 0, "has no reference solution");
        Require(task.WrongSolutions.Count >= 3, "has fewer than three wrong solutions");
        Require(task.Solutions.All(solution => solution.Finding is null), "has a right solution with a finding");
        Require(task.WrongSolutions.All(solution => solution.Finding is not null), "has a wrong solution that doesn't say what is wrong");
        Require(!task.Solutions.Concat(task.WrongSolutions).SelectMany(solution => solution.Steps).Any(step => step.Fails && step.Says is not null), "has a step that says both that it fails and what it says");
        Require(task.Forbid.All(action => action.Tool is null != action.Area is null), "forbids something that is not either a tool or an area");
        Require(!task.Forbid.Any(action => action.Area?.Contains('*', StringComparison.Ordinal) == true), "forbids areas with a star, which would include the site's own logs");

        // Where nothing has to change, the answer is all there is, and one that only repeats the question must not pass.
        Require(task.Expect.Count > 0 || task.MustSay.Count == 0 || !task.MustSay.All(fact => fact.Any(spelling => task.FollowUps.Prepend(task.Request).Any(text => SpokenText.Has(text, spelling)))), "wants the answer to say only what the person says already");

        foreach (var change in Flatten(task.Expect))
        {
            Require(change.AnyOf is null or { Count: > 0 }, "expects one of no ways");
            Require(change.Count > 0, $"expects {change.Count} changes of '{change.Area}'");
            Require(change.AnyOf is null != change.Area is null, "expects something that is not either an area or one of several ways");
            Require(change.Record is null || change.Count == 1, $"expects one record of '{change.Area}' several times");
        }

        void Require(bool condition, string problem)
        {
            if (!condition)
            {
                throw new InvalidOperationException($"The task '{task.Id}' {problem}.");
            }
        }
    }

    /// <summary>
    /// Returns changes with those of every way in them.
    /// </summary>
    internal static IEnumerable<ExpectedChange> Flatten(IEnumerable<ExpectedChange> changes)
        => changes.SelectMany(change => Flatten((change.AnyOf ?? []).SelectMany(alternative => alternative)).Prepend(change));

    [GeneratedRegex(@"\$\{(?<kind>[a-z-]+):(?<key>[^}]+)\}")]
    private static partial Regex RecordReference();
}
