using System.Text.Json;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.AI.Core;
using CrestApps.OrchardCore.Omnichannel.Core;
using CrestApps.OrchardCore.Omnichannel.Core.Models;
using CrestApps.OrchardCore.Omnichannel.Core.Services;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Omnichannel.Managements.AI;

/// <summary>
/// Deletes one of the business's own numbers or addresses (Manage channel endpoints), as the addresses API does, but
/// only when nothing uses it: every module that keeps a reference to an address says so through
/// <see cref="IOmnichannelAddressUsageProvider"/> (subject flows, activities and activity loads, entry points, queues,
/// default addresses, the agents that dial out or text from it), and the tool refuses while any of them does.
/// </summary>
internal sealed class DeleteOmnichannelAddressTool : AIFunction
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "deleteOmnichannelAddress";

    private static readonly JsonElement _jsonSchema = JsonSerializer.Deserialize<JsonElement>(
    """
    {
      "type": "object",
      "properties": {
        "id": {
          "type": "string",
          "description": "The ID of the address to delete, from listRecords with the kind omnichannelAddress."
        }
      },
      "required": ["id"],
      "additionalProperties": false
    }
    """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Deletes one of the business's own numbers or addresses. Refused while anything uses it (a subject flow, activities or activity loads not worked yet, an entry point, a queue, a default address, agents who dial out or text from it), and the refusal lists those uses. Calls and messages to a deleted number are no longer received.";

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

        if (!await AIModuleTools.IsAuthorizedAsync(services, OmnichannelConstants.Permissions.ManageChannelEndpoints))
        {
            return AIToolCallerAuthorization.NotAllowedMessage;
        }

        var id = AIModuleTools.ReadString(arguments, "id");

        if (id is null)
        {
            return "Nothing was deleted: give the ID of the address in id.";
        }

        var manager = services.GetRequiredService<ICatalogManager<OmnichannelChannelEndpoint>>();
        var address = await manager.FindByIdAsync(id, cancellationToken);

        if (address is null)
        {
            return $"Nothing was deleted: no address has the ID '{id}'. Use listRecords with the kind omnichannelAddress to find it.";
        }

        var uses = await OmnichannelAddressUsage.GetUsesAsync(services.GetServices<IOmnichannelAddressUsageProvider>(), address, cancellationToken);

        if (uses.Count > 0)
        {
            return $"Nothing was deleted: the address '{address.DisplayText}' ({address.Value}) is still used by {string.Join("; ", uses.Take(10))}{(uses.Count > 10 ? $"; and {uses.Count - 10} more" : string.Empty)}. Move those to another address first.";
        }

        await manager.DeleteAsync(address, cancellationToken);

        return AIModuleTools.Json(new
        {
            deleted = new
            {
                id = address.ItemId,
                displayText = address.DisplayText,
                value = address.Value,
            },
            note = "Calls and messages to this number or address are no longer received or routed by the site. The provider account still holds the number; release it at the provider if it is no longer wanted.",
        });
    }
}
