using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using CrestApps.Core.Models;
using CrestApps.Core.Services;
using CrestApps.Core.Templates.Services;
using CrestApps.OrchardCore.AI.Suggestions.Core.Services;
using CrestApps.OrchardCore.AI.Suggestions.Models;
using CrestApps.OrchardCore.AI.Suggestions.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using OrchardCore.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Tests.AISuggestions.Evaluation;

/// <summary>
/// Runs the AI evaluation sets of <c>tests/fixtures/psa/analytics/ai-evaluation/</c> (WP15-T00) against a deterministic
/// fake model: the production suggestion service, prompt templates and readers run as they do on a site; only the model
/// is fake. The hard gates (out of scope, must not contain, structure) hold on every case; the quality scores are compared
/// to the baseline recorded next to this file.
/// </summary>
internal static partial class AIEvaluationKit
{
    /// <summary>The model name the fake model answers as, recorded in the baselines.</summary>
    public const string FakeModelName = "deterministic-fake";

    /// <summary>How far a quality score may drop below its baseline.</summary>
    public const decimal Tolerance = 0.05m;

    public static string RepositoryRoot { get; } = FindRoot();

    /// <summary>
    /// Loads an evaluation set by its file name, such as <c>ticket-triage.json</c>.
    /// </summary>
    public static IReadOnlyList<JsonObject> LoadCases(string fileName)
    {
        var path = Path.Combine(RepositoryRoot, "tests", "fixtures", "psa", "analytics", "ai-evaluation", fileName);
        var root = JsonNode.Parse(File.ReadAllText(path))!.AsObject();

        return [.. root["cases"]!.AsArray().Select(node => node!.AsObject())];
    }

    /// <summary>
    /// Whether a fact (<c>{fact, match: [...]}</c>) is present in a text: any match string, ignoring case, after
    /// collapsing whitespace.
    /// </summary>
    public static bool Present(string text, JsonNode fact)
    {
        var normalized = Collapse(text);

        return fact?["match"]?.AsArray().Any(match => normalized.Contains(Collapse(match!.GetValue<string>()), StringComparison.OrdinalIgnoreCase)) == true;
    }

    /// <summary>
    /// The facts of a list present in a text.
    /// </summary>
    public static IReadOnlyList<string> PresentFacts(string text, JsonNode facts)
        => facts is JsonArray array
            ? [.. array.Where(fact => Present(text, fact)).Select(fact => fact!["fact"]?.GetValue<string>() ?? fact.ToJsonString())]
            : [];

    /// <summary>
    /// Everything a suggestion shows or keeps, as one text: what a leak check reads.
    /// </summary>
    public static string Everything(AISuggestionResult result, IEnumerable<AIModelPrompt> prompts = null)
        => string.Join(
            "\n",
            new[] { result?.Error, result?.Suggestion?.Text, result?.Suggestion?.Result?.ToJsonString(), result?.Suggestion?.Note }
                .Concat(result?.Suggestion?.Sources.Select(source => source.ToString()) ?? [])
                .Where(value => value is not null));

    /// <summary>
    /// The suggestion service of a site, with a fake model and the module's own prompt templates read from disk.
    /// </summary>
    /// <param name="answer">The fake model: the rendered system prompt and the input in, the answer out.</param>
    /// <param name="templateFolder">The module folder that holds <c>Templates/Prompts</c>, relative to <c>src/Modules</c>.</param>
    /// <param name="prompts">Collects every prompt sent to the model.</param>
    public static DefaultAISuggestionService CreateService(Func<AIModelPrompt, string> answer, string templateFolder, List<AIModelPrompt> prompts)
        => CreateService(answer, templateFolder, prompts, []);

    /// <summary>
    /// The suggestion service of a site, keeping the suggestions it creates in <paramref name="saved"/>.
    /// </summary>
    public static DefaultAISuggestionService CreateService(Func<AIModelPrompt, string> answer, string templateFolder, List<AIModelPrompt> prompts, List<AISuggestion> saved)
    {
        var model = new Mock<IAISuggestionModel>();
        model.Setup(value => value.IsAvailableAsync(It.IsAny<CancellationToken>())).ReturnsAsync(true);
        model.Setup(value => value.CompleteAsync(It.IsAny<AIModelPrompt>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((AIModelPrompt prompt, CancellationToken _) =>
            {
                prompts.Add(prompt);

                return new AIModelAnswer(answer(prompt), FakeModelName);
            });

        var templates = new Mock<ITemplateService>();
        templates.Setup(value => value.RenderAsync(It.IsAny<string>(), It.IsAny<IDictionary<string, object>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((string id, IDictionary<string, object> _, CancellationToken _) => Template(templateFolder, id));

        var manager = new Mock<ICatalogManager<AISuggestion>>();
        var number = 0;
        manager.Setup(value => value.NewAsync(It.IsAny<JsonNode>(), It.IsAny<CancellationToken>()))
            .Returns(() => ValueTask.FromResult(new AISuggestion { ItemId = "suggestion-" + (++number).ToString(CultureInfo.InvariantCulture) }));
        manager.Setup(value => value.ValidateAsync(It.IsAny<AISuggestion>(), It.IsAny<CancellationToken>()))
            .Returns(() => ValueTask.FromResult(new ValidationResultDetails()));
        manager.Setup(value => value.CreateAsync(It.IsAny<AISuggestion>(), It.IsAny<CancellationToken>()))
            .Returns((AISuggestion suggestion, CancellationToken _) =>
            {
                saved.Add(suggestion);

                return ValueTask.CompletedTask;
            });
        manager.Setup(value => value.FindByIdAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Returns((string id, CancellationToken _) => ValueTask.FromResult(saved.FirstOrDefault(suggestion => suggestion.ItemId == id)));
        manager.Setup(value => value.UpdateAsync(It.IsAny<AISuggestion>(), It.IsAny<JsonNode>(), It.IsAny<CancellationToken>()))
            .Returns(ValueTask.CompletedTask);

        var services = new ServiceCollection()
            .AddSingleton(templates.Object)
            .BuildServiceProvider();

        var clock = new Mock<IClock>();
        clock.SetupGet(value => value.UtcNow).Returns(new DateTime(2026, 12, 4, 12, 0, 0, DateTimeKind.Utc));

        return new DefaultAISuggestionService(
            manager.Object,
            model.Object,
            services.GetServices<IAISuggestionObserver>(),
            clock.Object,
            NullLogger<DefaultAISuggestionService>.Instance,
            new EvaluationLocalizer<DefaultAISuggestionService>(),
            templates: services.GetService<ITemplateService>());
    }

    /// <summary>
    /// A module's prompt template, as it ships, without its front matter. A missing template fails the test.
    /// </summary>
    public static string Template(string moduleFolder, string id)
    {
        var path = Path.Combine(RepositoryRoot, "src", "Modules", moduleFolder, "Templates", "Prompts", id + ".md");
        var text = File.ReadAllText(path);

        return FrontMatter().Replace(text, string.Empty).Trim();
    }

    /// <summary>
    /// Compares quality scores to the baseline recorded for a set, or records it when there is none (or when
    /// <c>AI_EVALUATION_RECORD=1</c>). A score may drop at most <see cref="Tolerance"/>.
    /// </summary>
    public static void AssertBaseline(string setName, IReadOnlyDictionary<string, decimal> scores, IEnumerable<string> templates)
    {
        var folder = Path.Combine(RepositoryRoot, "tests", "CrestApps.OrchardCore.Tests", "AISuggestions", "Evaluation", "Baselines");
        var path = Path.Combine(folder, setName + ".baseline.json");

        if (!File.Exists(path) || Environment.GetEnvironmentVariable("AI_EVALUATION_RECORD") == "1")
        {
            Directory.CreateDirectory(folder);

            var baseline = new JsonObject
            {
                ["set"] = setName,
                ["model"] = FakeModelName,
                ["templates"] = new JsonArray([.. templates.Distinct().Order(StringComparer.Ordinal).Select(template => (JsonNode)JsonValue.Create(template))]),
                ["recorded"] = DateTime.UtcNow.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                ["tolerance"] = Tolerance,
                ["scores"] = new JsonObject([.. scores.OrderBy(pair => pair.Key, StringComparer.Ordinal).Select(pair => KeyValuePair.Create(pair.Key, (JsonNode)JsonValue.Create(Math.Round(pair.Value, 4))))]),
            };

            File.WriteAllText(path, baseline.ToJsonString(new JsonSerializerOptions { WriteIndented = true }) + "\n");

            return;
        }

        var recorded = JsonNode.Parse(File.ReadAllText(path))!["scores"]!.AsObject();
        var drops = new List<string>();

        foreach (var (name, score) in scores)
        {
            if (recorded[name] is { } value && score < value.GetValue<decimal>() - Tolerance)
            {
                drops.Add($"{name}: {score:0.####} < baseline {value.GetValue<decimal>():0.####}");
            }
        }

        Assert.True(drops.Count == 0, $"The {setName} scores dropped below the baseline: {string.Join("; ", drops)}");
    }

    /// <summary>
    /// Fails with every hard-gate failure of a set at once.
    /// </summary>
    public static void AssertGates(string setName, IReadOnlyList<string> failures)
        => Assert.True(failures.Count == 0, $"{setName} hard gates failed:\n{string.Join("\n", failures)}");

    public static string String(JsonNode node, string name)
        => node?[name] is JsonValue value && value.TryGetValue<string>(out var text) ? text : null;

    public static IReadOnlyList<string> Strings(JsonNode node, string name)
        => node?[name] is JsonArray array ? [.. array.Select(item => item?.GetValue<string>()).Where(item => item is not null)] : [];

    public static DateTime Utc(JsonNode node, string name)
        => DateTime.Parse(String(node, name), CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal);

    /// <summary>
    /// The words of four letters or more of a text, lower case: what the fake models match on.
    /// </summary>
    public static HashSet<string> Words(string text)
        => [.. WordPattern().Matches(text ?? string.Empty).Select(match => match.Value.ToLowerInvariant()).Where(word => word.Length >= 4)];

    private static string Collapse(string text)
        => Whitespace().Replace(text ?? string.Empty, " ").Trim();

    private static string FindRoot()
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
        {
            if (File.Exists(Path.Combine(directory.FullName, "CrestApps.OrchardCore.slnx")))
            {
                return directory.FullName;
            }
        }

        throw new DirectoryNotFoundException("The repository root was not found above the test output folder.");
    }

    [GeneratedRegex(@"\A---.*?---", RegexOptions.Singleline)]
    private static partial Regex FrontMatter();

    [GeneratedRegex(@"\s+")]
    private static partial Regex Whitespace();

    [GeneratedRegex(@"[\p{L}\p{N}][\p{L}\p{N}\-]*")]
    private static partial Regex WordPattern();
}

/// <summary>
/// A localizer that returns the text it is given, formatted with its arguments.
/// </summary>
internal sealed class EvaluationLocalizer<T> : IStringLocalizer<T>
{
    public LocalizedString this[string name]
        => new(name, name);

    public LocalizedString this[string name, params object[] arguments]
    {
        get
        {
            var text = name;

            // A plural is given as the forms and the count, which is the first argument of each form.
            if (arguments is [PluralizationArgument plural])
            {
                text = plural.Count == 1 ? plural.Forms[0] : plural.Forms[^1];
                arguments = [plural.Count, .. plural.Arguments];
            }

            return new(name, string.Format(CultureInfo.InvariantCulture, text, arguments));
        }
    }

    public IEnumerable<LocalizedString> GetAllStrings(bool includeParentCultures)
        => [];
}
