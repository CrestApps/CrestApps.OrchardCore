using System.Text.Json;
using System.Text.Json.Nodes;
using CrestApps.Core.AI.Extensions;
using CrestApps.OrchardCore.AI.Core;
using Microsoft.Extensions.AI;

namespace CrestApps.OrchardCore.AI.Agent.AdminSchemes;

/// <summary>
/// Makes an admin color scheme the default one. Everyone who hasn't picked their own scheme sees the admin in its
/// colors at once, so the tool asks for approval.
/// </summary>
public sealed class SetDefaultAdminSchemeTool : AIFunction
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "setDefaultAdminScheme";

    private static readonly JsonElement _jsonSchema = JsonSerializer.Deserialize<JsonElement>(
    """
    {
      "type": "object",
      "properties": {
        "scheme": {
          "type": "string",
          "description": "The id or name of the scheme to make the default, from listAdminSchemes."
        }
      },
      "required": ["scheme"],
      "additionalProperties": false
    }
    """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Makes an admin color scheme the default one, so everyone who hasn't picked their own scheme sees the admin in its colors. Use it only when the person asks to change the default for everyone.";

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

        var services = arguments.Services;

        if (!await AgentToolAuthorization.IsAuthorizedAsync(services, OrchardCorePermissions.ApplyTheme))
        {
            return AIToolCallerAuthorization.NotAllowedMessage;
        }

        arguments.TryGetFirstString("scheme", out var key);

        var read = await AdminSchemeToolSupport.ReadAsync(services);

        if (read is null)
        {
            return "Nothing was changed: the admin color schemes cannot be read on this site.";
        }

        var (schemes, defaultId) = read.Value;
        var scheme = AdminSchemeToolSupport.Find(schemes, key);

        if (scheme is null)
        {
            return $"Nothing was changed: there is no admin color scheme '{key}'. Call listAdminSchemes for the ids and names.";
        }

        var id = AdminSchemeToolSupport.IdOf(scheme);

        if (id == defaultId)
        {
            return $"Nothing was changed: '{scheme[AdminSchemeToolSupport.NameKey]?.GetValue<string>()}' is already the default scheme.";
        }

        var errors = await RecipeStepRunner.RunAsync(services, AdminSchemeToolSupport.RecipeStepName, new JsonObject
        {
            ["name"] = AdminSchemeToolSupport.RecipeStepName,
            ["Schemes"] = new JsonArray(),
            ["DefaultSchemeId"] = id,
        });

        if (errors.Count > 0)
        {
            return $"Nothing was changed: {string.Join(" ", errors)}";
        }

        return AgentToolResults.Json(new
        {
            id,
            name = scheme[AdminSchemeToolSupport.NameKey]?.GetValue<string>(),
            previousDefaultSchemeId = defaultId,
            link = AdminSchemeToolSupport.SchemesPath(services),
            message = "This scheme is now the default. Everyone who hasn't picked their own scheme sees it; anyone can still pick another one from the theme menu in the top bar.",
        });
    }
}
