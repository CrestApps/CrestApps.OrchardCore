using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace CrestApps.OrchardCore.OfficeEvaluation.Running;

/// <summary>
/// The model an assistant is measured with: how a site is told about it, and what its tokens cost.
/// </summary>
/// <remarks>
/// It is read from a JSON file. <c>${env:NAME}</c> in it stands for an environment variable with a secret, so a file never has
/// a key, and <c>${setting:NAME}</c> for one that may be in results, such as the name of a model. Either can have a default
/// after a bar: <c>${setting:NAME|default}</c>.
/// </remarks>
public sealed partial record OfficeModel
{
    private static readonly JsonSerializerOptions _options = new(JsonSerializerDefaults.Web);

    /// <summary>
    /// Gets the name of the model in results, with the effort or reasoning it is asked for.
    /// </summary>
    public required string Name { get; init; }

    /// <summary>
    /// Gets the recipe steps that add the connection and the deployment, and make it the default one.
    /// </summary>
    public required JsonArray Steps { get; init; }

    /// <summary>
    /// Gets the features of the site it needs, such as the one of its provider.
    /// </summary>
    public IReadOnlyList<string> Features { get; init; } = [];

    /// <summary>
    /// Gets the hosts the site may reach for it, with their port when it isn't the usual one, or their addresses.
    /// </summary>
    public IReadOnlyList<string> Hosts { get; init; } = [];

    /// <summary>
    /// Gets the exact ids the provider may answer with. Any other one is another model, and the run doesn't count. Empty
    /// accepts every id.
    /// </summary>
    public IReadOnlyList<string> AnswersAs { get; init; } = [];

    /// <summary>
    /// Gets the price of a million input tokens that were not cached, in US dollars.
    /// </summary>
    public decimal InputPrice { get; init; }

    /// <summary>
    /// Gets the price of a million input tokens from the provider's cache, in US dollars.
    /// </summary>
    public decimal CachedInputPrice { get; init; }

    /// <summary>
    /// Gets the price of a million output tokens, in US dollars.
    /// </summary>
    public decimal OutputPrice { get; init; }

    /// <summary>
    /// Gets the values of the environment variables with secrets that the file names. None of them may be in a result.
    /// </summary>
    internal IReadOnlyList<string> Secrets { get; private init; } = [];

    /// <summary>
    /// Reads a model.
    /// </summary>
    /// <param name="path">The file.</param>
    /// <returns>The model.</returns>
    public static OfficeModel Load(string path)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);

        var secrets = new List<string>();
        var text = EnvironmentReference().Replace(File.ReadAllText(path), match =>
        {
            var name = match.Groups["name"].Value;
            var value = Environment.GetEnvironmentVariable(name);

            if (string.IsNullOrEmpty(value))
            {
                value = match.Groups["default"].Success ? match.Groups["default"].Value : throw new InvalidOperationException($"The model '{path}' needs the environment variable {name}.");
            }
            else if (match.Groups["kind"].Value == "env")
            {
                secrets.Add(value);
            }

            // The value goes into a JSON text.
            return JsonEncodedText.Encode(value).ToString();
        });

        return JsonSerializer.Deserialize<OfficeModel>(text, _options) with { Secrets = secrets };
    }

    /// <inheritdoc/>
    public override string ToString()
        => Name;

    /// <summary>
    /// Works out what a call of the model cost.
    /// </summary>
    /// <param name="call">The call.</param>
    /// <returns>The cost in US dollars.</returns>
    public decimal GetCost(ModelCall call)
    {
        ArgumentNullException.ThrowIfNull(call);

        return ((Math.Max(0, call.InputTokens - call.CachedInputTokens) * InputPrice) + (call.CachedInputTokens * CachedInputPrice) + (call.OutputTokens * OutputPrice)) / 1_000_000m;
    }

    [GeneratedRegex(@"\$\{(?<kind>env|setting):(?<name>[A-Za-z_][A-Za-z0-9_]*)(\|(?<default>[^}]*))?\}")]
    private static partial Regex EnvironmentReference();
}
