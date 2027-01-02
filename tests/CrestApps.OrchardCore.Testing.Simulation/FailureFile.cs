using System.Text.Json;
using System.Text.Json.Serialization;

namespace CrestApps.OrchardCore.Testing.Simulation;

/// <summary>
/// A failed run as a file: enough to repeat it on another machine, and to see what was wrong without repeating it.
/// </summary>
/// <typeparam name="TScenario">The type of the scenarios.</typeparam>
public sealed record FailureFile<TScenario>
{
    private static readonly JsonSerializerOptions _options = new()
    {
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Converters = { new JsonStringEnumConverter() },
    };

    /// <summary>
    /// Gets the version of the kit that wrote the file.
    /// </summary>
    public int KitVersion { get; init; } = SimulationKit.Version;

    /// <summary>
    /// Gets the name of the scenario type.
    /// </summary>
    public string ScenarioType { get; init; }

    /// <summary>
    /// Gets the version of the scenario type.
    /// </summary>
    public int ScenarioVersion { get; init; }

    /// <summary>
    /// Gets the commit the run was of.
    /// </summary>
    public string Commit { get; init; }

    /// <summary>
    /// Gets the seed of the original run.
    /// </summary>
    public string Seed { get; init; }

    /// <summary>
    /// Gets the rule that didn't hold.
    /// </summary>
    public string RuleId { get; init; }

    /// <summary>
    /// Gets what was wrong.
    /// </summary>
    public string Message { get; init; }

    /// <summary>
    /// Gets what the run looked like then.
    /// </summary>
    public IReadOnlyDictionary<string, string> State { get; init; }

    /// <summary>
    /// Gets the smallest scenario that fails.
    /// </summary>
    public TScenario Scenario { get; init; }

    /// <summary>
    /// Gets the scenario that failed first. Making a scenario smaller can end at another defect, so both are kept.
    /// </summary>
    public TScenario Original { get; init; }

    /// <summary>
    /// Gets what happened in the run of the smallest scenario.
    /// </summary>
    public IReadOnlyList<SimulationTraceEntry> Trace { get; init; } = [];

    /// <summary>
    /// Gets other facts about where it ran, such as the kind of database.
    /// </summary>
    public IReadOnlyDictionary<string, string> Environment { get; init; }

    /// <summary>
    /// Reads a file.
    /// </summary>
    /// <param name="path">Where it is.</param>
    /// <param name="runner">The runner the scenario is for.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <exception cref="InvalidDataException">Thrown when the file is of another kit version or scenario type.</exception>
    public static async Task<FailureFile<TScenario>> ReadAsync(string path, ScenarioRunner<TScenario> runner, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(runner);

        using var document = JsonDocument.Parse(await File.ReadAllTextAsync(path, cancellationToken));
        var header = document.RootElement;
        var kitVersion = header.TryGetProperty(nameof(KitVersion), out var kit) && kit.TryGetInt32(out var number) ? number : 0;

        if (kitVersion != SimulationKit.Version)
        {
            throw new InvalidDataException($"The failure file '{path}' was written by version {kitVersion} of the simulation kit, and this is version {SimulationKit.Version}. Run it on the commit it names.");
        }

        var type = header.TryGetProperty(nameof(ScenarioType), out var name) ? name.GetString() : null;
        var version = header.TryGetProperty(nameof(ScenarioVersion), out var of) && of.TryGetInt32(out number) ? number : 0;

        if (type != runner.Name || version != runner.Version)
        {
            throw new InvalidDataException($"The failure file '{path}' holds a scenario of the type '{type}', version {version}. Expected is '{runner.Name}', version {runner.Version}.");
        }

        return header.Deserialize<FailureFile<TScenario>>(_options);
    }

    /// <summary>
    /// Writes the file.
    /// </summary>
    /// <param name="path">Where to write it. Its folder is made when it is missing.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    public async Task WriteAsync(string path, CancellationToken cancellationToken = default)
    {
        if (Path.GetDirectoryName(path) is { Length: > 0 } folder)
        {
            Directory.CreateDirectory(folder);
        }

        await File.WriteAllTextAsync(path, JsonSerializer.Serialize(this, _options).ReplaceLineEndings("\n") + "\n", cancellationToken);
    }
}
