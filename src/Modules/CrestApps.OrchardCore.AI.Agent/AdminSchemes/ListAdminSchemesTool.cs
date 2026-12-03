using System.Text.Json;
using CrestApps.OrchardCore.AI.Core;
using Microsoft.Extensions.AI;

namespace CrestApps.OrchardCore.AI.Agent.AdminSchemes;

/// <summary>
/// Lists the admin color schemes, as the Schemes page of The Admin Theme does: each scheme's four colors, whether it is
/// the default everyone sees, and whether the theme added it.
/// </summary>
public sealed class ListAdminSchemesTool : AIFunction
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "listAdminSchemes";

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
    public override string Description => "Lists the admin color schemes with their four colors (primary, deep, ink, accent), which one is the default everyone sees, and which ones the admin theme added.";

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

        var read = await AdminSchemeToolSupport.ReadAsync(services);

        if (read is null)
        {
            return "The admin color schemes cannot be read on this site: The Admin Theme's export step isn't available.";
        }

        var (schemes, defaultId) = read.Value;

        return AgentToolResults.Json(new
        {
            items = schemes.Select(scheme => AdminSchemeToolSupport.Describe(scheme, defaultId)).ToList(),
            defaultSchemeId = defaultId,
            link = AdminSchemeToolSupport.SchemesPath(services),
            note = "The default scheme is what everyone sees until they pick another one from the theme menu in the top bar.",
        });
    }
}
