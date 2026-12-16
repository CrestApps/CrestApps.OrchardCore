using CrestApps.OrchardCore.AI.Core.Catalogs;
using System.Security.Claims;
using System.Text.Json;
using CrestApps.Core;
using CrestApps.OrchardCore.ContactCenter.Core.Models;
using CrestApps.OrchardCore.ContactCenter.Core.Services;
using CrestApps.OrchardCore.Omnichannel.Core;
using CrestApps.OrchardCore.Omnichannel.Core.Models;
using CrestApps.OrchardCore.Omnichannel.Core.Services;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Security.Permissions;
using OrchardCore.Users;

namespace CrestApps.OrchardCore.ContactCenter.AI;

/// <summary>
/// Sets which agents dial out from one of the business's phone numbers (its outbound line), as the number's Outbound
/// Line card does: the list given replaces the line's agents, and the address manager runs the line's rule that an
/// agent dials out from one line only. It needs Manage channel endpoints, as the addresses page does.
/// </summary>
internal sealed class SetOutboundLineAgentsTool : ContactCenterSetupToolBase
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "setOutboundLineAgents";

    private static readonly JsonElement _jsonSchema = Schema(
    """
    {
      "type": "object",
      "properties": {
        "addressId": {
          "type": "string",
          "description": "The business's phone number, by ID (listRecords with the kind omnichannelAddress)."
        },
        "users": {
          "type": "array",
          "items": { "type": "string" },
          "description": "The users who dial out from this number, by user ID or user name. It replaces the line's whole list; an empty list leaves the line without agents."
        }
      },
      "required": ["addressId", "users"],
      "additionalProperties": false
    }
    """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Sets which agents dial out from one of the business's phone numbers (its outbound line). The list replaces the line's agents; an agent can be on one line only.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _jsonSchema;

    /// <inheritdoc/>
    protected override Permission Permission => OmnichannelConstants.Permissions.ManageChannelEndpoints;

    /// <inheritdoc/>
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        var reader = new CatalogToolArguments(arguments);
        var addressId = reader.GetString("addressId");
        var manager = services.GetRequiredService<IOmnichannelChannelEndpointManager>();
        var address = addressId is null ? null : await manager.FindByIdAsync(addressId, cancellationToken);

        if (address is null)
        {
            return $"Nothing was saved: no address has the ID '{addressId}'. Use listRecords with the kind omnichannelAddress to find it.";
        }

        if (!string.Equals(address.GetAddressType(), OmnichannelAddressTypes.PhoneNumber, StringComparison.OrdinalIgnoreCase))
        {
            return $"Nothing was saved: '{address.DisplayText}' is not a phone number, so it has no outbound line.";
        }

        if (!reader.Has("users"))
        {
            return "Nothing was saved: give the users in users (an empty list removes every agent from the line).";
        }

        var userManager = services.GetRequiredService<UserManager<IUser>>();
        var userIds = new List<string>();
        var names = new List<string>();

        foreach (var value in reader.GetStringList("users"))
        {
            var found = await userManager.FindByIdAsync(value) ?? await userManager.FindByNameAsync(value);

            if (found is null)
            {
                return $"Nothing was saved: no user has the ID or user name '{value}'.";
            }

            var userId = await userManager.GetUserIdAsync(found);

            if (!userIds.Contains(userId, StringComparer.Ordinal))
            {
                userIds.Add(userId);
                names.Add(await userManager.GetUserNameAsync(found));
            }
        }

        var stored = address.TryGet<OutboundLineSettings>(out var line) ? line : null;

        address.Put(new OutboundLineSettings { UserIds = userIds });

        var validation = await manager.ValidateAsync(address, cancellationToken);

        if (validation is not null && !validation.Succeeded)
        {
            // A refused change leaves the loaded address's line as it was, so a later change doesn't save it.
            if (stored is null)
            {
                address.Remove<OutboundLineSettings>();
            }
            else
            {
                address.Put(stored);
            }

            return "Nothing was saved: " + string.Join(" ", validation.Errors.Select(error => error.ErrorMessage).Distinct(StringComparer.Ordinal));
        }

        await manager.UpdateAsync(address, cancellationToken: cancellationToken);

        return Json(new
        {
            saved = new
            {
                addressId = address.ItemId,
                number = address.Value,
                agents = names,
            },
            note = userIds.Count == 0
                ? "Nobody dials out from this number now."
                : "These agents dial out from this number from their next call.",
        });
    }
}
