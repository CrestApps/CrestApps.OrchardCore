using System.Text.Json;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Seo;

namespace CrestApps.OrchardCore.AI.Agent.Seo;

/// <summary>
/// Returns the robots.txt content the site serves: the static file when the site has one, otherwise the file Orchard
/// Core builds from the settings and from what other features add.
/// </summary>
public sealed class GetRobotsTxtTool : AIFunction
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "getRobotsTxt";

    private const int MaxLength = 20_000;

    private static readonly JsonElement _jsonSchema = JsonSerializer.Deserialize<JsonElement>(
    """
    {
      "type": "object",
      "properties": {},
      "required": [],
      "additionalProperties": false
    }
    """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Returns the robots.txt content the site currently serves, and says whether it comes from the robots settings or from a physical robots.txt file that overrides them. Use it to check the effect of the robots settings before or after changing them.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _jsonSchema;

    /// <inheritdoc/>
    public override IReadOnlyDictionary<string, object> AdditionalProperties { get; } = new Dictionary<string, object>()
    {
        ["Strict"] = false,
    };

    /// <inheritdoc/>
    protected override async ValueTask<object> InvokeCoreAsync(AIFunctionArguments arguments, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(arguments);
        ArgumentNullException.ThrowIfNull(arguments.Services);

        var robotsFile = await arguments.Services.GetRequiredService<IRobotsFileService>().GetAsync();
        var fromFile = robotsFile.IsStaticFile;
        var content = await robotsFile.ReadContentAsync(cancellationToken);
        var truncated = content.Length > MaxLength;

        return AgentToolResults.Json(new
        {
            source = fromFile
                ? "file"
                : "settings",
            content = truncated
                ? content.Substring(0, MaxLength)
                : content,
            truncated = truncated
                ? true
                : (bool?)null,
            note = fromFile
                ? "A physical robots.txt file is in the static files of the site. It is served as it is, and the robots settings have no effect until the file is removed."
                : "The content is built from the robots settings (Settings, Search, Search Engine Optimization, Robots) and from what other features add, such as the sitemaps.",
        });
    }
}
