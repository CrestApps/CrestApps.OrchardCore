using System.Security.Claims;
using System.Text.Json;
using CrestApps.Core;
using CrestApps.OrchardCore.ContactCenter.Core;
using CrestApps.OrchardCore.ContactCenter.Core.Models;
using CrestApps.OrchardCore.ContactCenter.Core.Services;
using CrestApps.OrchardCore.Omnichannel.Core;
using CrestApps.OrchardCore.Omnichannel.Core.Models;
using CrestApps.OrchardCore.Omnichannel.Core.Services;
using CrestApps.OrchardCore.Omnichannel.Messaging.Core.Channels;
using CrestApps.OrchardCore.Omnichannel.Messaging.Core.Models;
using CrestApps.OrchardCore.Omnichannel.Messaging.Models;
using CrestApps.OrchardCore.Omnichannel.Messaging.Services;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using OrchardCore.Environment.Shell;
using OrchardCore.Security.Permissions;
using OrchardCore.Users;

namespace CrestApps.OrchardCore.Omnichannel.Messaging.AI;

/// <summary>
/// Sets which agents text from one of the business's addresses, on every messaging channel it has, as the address's
/// Messaging card does (<see cref="MessagingSetupRules"/>). That an agent texts from one address per channel is checked
/// by the address's rules when it is saved, and a conflict is refused.
/// </summary>
internal sealed class SetTextingAgentsTool : MessagingAIToolBase
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "setTextingAgents";

    private static readonly JsonElement _jsonSchema = Schema(
    """
    {
      "type": "object",
      "properties": {
        "addressId": {
          "type": "string",
          "description": "The ID of the business's address (listRecords with the kind omnichannelAddress)."
        },
        "agents": {
          "type": "array",
          "items": { "type": "string" },
          "description": "The user names or user IDs of the agents who text from it. The list replaces the current one; an empty list clears it."
        }
      },
      "required": ["addressId", "agents"],
      "additionalProperties": false
    }
    """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Sets which agents text from one of the business's addresses, on every messaging channel it has (text messages, e-mail and others). The list replaces the current one; an agent can text from one address per channel.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _jsonSchema;

    /// <inheritdoc/>
    protected override Permission Permission => OmnichannelConstants.Permissions.ManageChannelEndpoints;

    /// <inheritdoc/>
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        var addressId = ReadString(arguments, "addressId");
        var manager = services.GetRequiredService<IOmnichannelChannelEndpointManager>();
        var endpoint = addressId is null ? null : await manager.FindByIdAsync(addressId, cancellationToken);

        if (endpoint is null)
        {
            return $"Nothing was saved: no address has the ID '{addressId}'. Use listRecords with the kind omnichannelAddress to find it.";
        }

        var channels = MessagingSetupRules.GetMessagingCapabilities(
            endpoint,
            services.GetRequiredService<IMessagingChannelResolver>(),
            services.GetRequiredService<IOptions<OmnichannelAddressOptions>>().Value);

        if (channels.Count == 0)
        {
            return $"Nothing was saved: {endpoint.Value} is not used for texting or other messaging, so no agent texts from it.";
        }

        var userManager = services.GetRequiredService<UserManager<IUser>>();
        var userIds = new List<string>();
        var agents = new List<string>();

        if (arguments.TryGetValue("agents", out var given) && given is not null)
        {
            var values = given switch
            {
                JsonElement { ValueKind: JsonValueKind.Array } array => array.EnumerateArray().Select(item => item.ToString()),
                IEnumerable<string> texts => texts,
                _ => [given.ToString()],
            };

            foreach (var value in values.Where(value => !string.IsNullOrWhiteSpace(value)).Select(value => value.Trim()))
            {
                var agent = await userManager.FindByIdAsync(value) ?? await userManager.FindByNameAsync(value);

                if (agent is null)
                {
                    return $"Nothing was saved: no user has the ID or user name '{value}'.";
                }

                userIds.Add(await userManager.GetUserIdAsync(agent));
                agents.Add(await userManager.GetUserNameAsync(agent));
            }
        }

        // The change is checked on a copy, so a refused one leaves the stored address as it was.
        var working = endpoint.Clone();
        MessagingSetupRules.ApplyTextingAgents(working, userIds);

        var validation = await manager.ValidateAsync(working, cancellationToken);

        if (validation is not null && !validation.Succeeded)
        {
            return "Nothing was saved: " + string.Join(" ", validation.Errors.Select(error => error.ErrorMessage).Where(message => !string.IsNullOrWhiteSpace(message)));
        }

        MessagingSetupRules.ApplyTextingAgents(endpoint, userIds);
        await manager.UpdateAsync(endpoint, cancellationToken: cancellationToken);

        return Json(new
        {
            address = endpoint.Value,
            channels,
            textingAgents = agents,
        });
    }
}

/// <summary>
/// Sets how a texting or e-mail entry point hands out its conversations (a shared pool, or routed by the routing rules
/// while Routed Distribution is on), its auto-reply and its auto-reply while closed, as the entry point's Messaging card
/// does (<see cref="MessagingSetupRules"/>). It needs Manage queues, as the entry points page does.
/// </summary>
internal sealed class SaveMessagingEntryPointSettingsTool : MessagingAIToolBase
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "saveMessagingEntryPointSettings";

    private static readonly JsonElement _jsonSchema = Schema(
    """
    {
      "type": "object",
      "properties": {
        "entryPointId": {
          "type": "string",
          "description": "The ID of a texting or e-mail entry point (listRecords with the kind contactCenterEntryPoint)."
        },
        "distributionMode": {
          "type": "string",
          "enum": ["SharedPool", "Routed"],
          "description": "SharedPool: any agent of the queue picks conversations up. Routed: the routing rules hand them out (needs Routed Distribution)."
        },
        "autoReplyMessage": {
          "type": "string",
          "description": "The reply sent when a conversation starts; an empty text clears it."
        },
        "closedAutoReplyMessage": {
          "type": "string",
          "description": "The reply sent while the entry point is closed; an empty text clears it."
        }
      },
      "required": ["entryPointId"],
      "additionalProperties": false
    }
    """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Sets how a texting or e-mail entry point hands out its conversations (a shared pool, or routed by the routing rules), its auto-reply and its auto-reply while closed. Values left out stay as they are.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _jsonSchema;

    /// <inheritdoc/>
    protected override Permission Permission => ContactCenterPermissions.ManageQueues;

    /// <inheritdoc/>
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        var entryPointId = ReadString(arguments, "entryPointId");
        var manager = services.GetRequiredService<IContactCenterEntryPointManager>();
        var entryPoint = entryPointId is null ? null : await manager.FindByIdAsync(entryPointId, cancellationToken);

        if (entryPoint is null)
        {
            return $"Nothing was saved: no entry point has the ID '{entryPointId}'. Use listRecords with the kind contactCenterEntryPoint to find it.";
        }

        if (services.GetRequiredService<IMessagingChannelResolver>().Get(entryPoint.GetChannel()) is null)
        {
            return $"Nothing was saved: the entry point '{entryPoint.Name}' answers calls, not texts or e-mail.";
        }

        var current = entryPoint.TryGet<MessagingEntryPointSettings>(out var stored) ? stored : new MessagingEntryPointSettings();
        var mode = current.DistributionMode;
        var modeText = ReadString(arguments, "distributionMode");

        if (modeText is not null && !Enum.TryParse(modeText, ignoreCase: true, out mode))
        {
            return "Nothing was saved: distributionMode must be SharedPool or Routed.";
        }

        var routedEnabled = await MessagingSetupRules.IsRoutedDistributionEnabledAsync(services.GetRequiredService<IShellFeaturesManager>());
        var hadSettings = stored is not null;

        MessagingSetupRules.ApplyEntryPointSettings(
            entryPoint,
            mode,
            routedEnabled,
            arguments.ContainsKey("autoReplyMessage") ? ReadString(arguments, "autoReplyMessage") : current.AutoReplyMessage,
            arguments.ContainsKey("closedAutoReplyMessage") ? ReadString(arguments, "closedAutoReplyMessage") : current.ClosedAutoReplyMessage);

        var validation = await manager.ValidateAsync(entryPoint, cancellationToken);

        if (validation is not null && !validation.Succeeded)
        {
            // A refused change leaves the loaded entry point's settings as they were.
            entryPoint.Put(hadSettings ? current : new MessagingEntryPointSettings());

            return "Nothing was saved: " + string.Join(" ", validation.Errors.Select(error => error.ErrorMessage).Where(message => !string.IsNullOrWhiteSpace(message)));
        }

        await manager.UpdateAsync(entryPoint, cancellationToken: cancellationToken);

        var saved = entryPoint.TryGet<MessagingEntryPointSettings>(out var settings) ? settings : new MessagingEntryPointSettings();

        return Json(new
        {
            entryPoint = entryPoint.Name,
            distributionMode = saved.DistributionMode.ToString(),
            autoReplyMessage = saved.AutoReplyMessage,
            closedAutoReplyMessage = saved.ClosedAutoReplyMessage,
            note = mode == ConversationDistributionMode.Routed && !routedEnabled
                ? "Routed distribution needs the Routed Distribution feature, which is off, so the conversations go to the shared pool."
                : null,
        });
    }
}
