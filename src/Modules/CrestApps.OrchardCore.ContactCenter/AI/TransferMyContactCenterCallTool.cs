using CrestApps.OrchardCore.AI.Core.Catalogs;
using System.Security.Claims;
using System.Text.Json;
using CrestApps.OrchardCore.ContactCenter.Core;
using CrestApps.OrchardCore.ContactCenter.Core.Models;
using CrestApps.OrchardCore.ContactCenter.Core.Services;
using CrestApps.OrchardCore.ContactCenter.Models;
using Microsoft.Extensions.AI;
using CrestApps.OrchardCore.PhoneNumbers;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.ContactCenter.AI;

/// <summary>
/// Transfers the signed-in agent's own live contact center call to a queue, an agent or a number, or starts, completes or
/// cancels a consult (a warm transfer), as the soft phone's transfer panel does, through
/// <see cref="IContactCenterTransferService"/> and <see cref="IWarmTransferService"/>, which check the caller's control
/// of the call and the external-transfer permission and policy. It acts on the caller's own call only.
/// </summary>
internal sealed class TransferMyContactCenterCallTool : ContactCenterSetupToolBase
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "transferMyContactCenterCall";

    private static readonly JsonElement _jsonSchema = Schema(
    """
    {
      "type": "object",
      "properties": {
        "action": {
          "type": "string",
          "enum": ["transfer", "startConsult", "completeConsult", "cancelConsult"],
          "description": "transfer hands the call over at once. startConsult rings the target while the customer holds, completeConsult hands the call to them, cancelConsult goes back to the customer."
        },
        "targetType": {
          "type": "string",
          "enum": ["queue", "agent", "number"],
          "description": "For transfer and startConsult: what the target is. A consult goes to an agent or a number."
        },
        "target": {
          "type": "string",
          "description": "The queue (ID or name), the agent (ID or user name) or the number with its country code."
        }
      },
      "required": ["action"],
      "additionalProperties": false
    }
    """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Transfers the calling agent's own live contact center call to a queue, an agent or a number, or starts, completes or cancels a consult with an agent or a number. External numbers need the external transfer permission.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _jsonSchema;

    /// <inheritdoc/>
    protected override Permission Permission => ContactCenterPermissions.SignIntoQueues;

    /// <inheritdoc/>
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        var userId = ContactCenterOperationsSupport.GetUserId(user);

        if (userId is null)
        {
            return NotAllowedMessage;
        }

        var reader = new CatalogToolArguments(arguments);
        var action = reader.GetString("action");

        if (action is not ("transfer" or "startConsult" or "completeConsult" or "cancelConsult"))
        {
            return "Nothing was done: action must be transfer, startConsult, completeConsult or cancelConsult.";
        }

        var (_, interaction, error) = await MyContactCenterCall.FindAsync(services, userId, cancellationToken);

        if (interaction is null)
        {
            return $"Nothing was done: {error}";
        }

        var warm = services.GetService<IWarmTransferService>();

        if (action is "completeConsult" or "cancelConsult")
        {
            if (warm is null)
            {
                return "Nothing was done: consults are not available on this site.";
            }

            var command = new WarmTransferCommand { InteractionId = interaction.ItemId, UserId = userId, Principal = user };
            var settled = action == "completeConsult"
                ? await warm.CompleteAsync(command, cancellationToken)
                : await warm.CancelAsync(command, cancellationToken);

            return Consult(action, settled);
        }

        var (targetType, targetId, targetError) = await ReadTargetAsync(services, reader, consult: action == "startConsult", cancellationToken);

        if (targetError is not null)
        {
            return $"Nothing was done: {targetError}";
        }

        if (action == "startConsult")
        {
            if (warm is null)
            {
                return "Nothing was done: consults are not available on this site.";
            }

            var started = await warm.StartAsync(new WarmTransferRequest
            {
                InteractionId = interaction.ItemId,
                UserId = userId,
                Principal = user,
                TargetType = targetType,
                TargetId = targetId,
            }, cancellationToken);

            return Consult(action, started);
        }

        var transferService = services.GetService<IContactCenterTransferService>();

        if (transferService is null)
        {
            return "Nothing was done: call transfers are not available on this site.";
        }

        var result = await transferService.TransferAsync(new TransferRequest
        {
            InteractionId = interaction.ItemId,
            Type = InteractionTransferType.Blind,
            TargetType = targetType,
            TargetId = targetId,
            InitiatedByUserId = userId,
            Principal = user,
        }, cancellationToken);

        return Json(new
        {
            succeeded = result.Succeeded,
            action,
            message = result.Succeeded ? result.Reason ?? "The call was transferred." : $"Nothing was done: {result.Reason}",
        });
    }

    private static async Task<(InteractionTransferTargetType Type, string Id, string Error)> ReadTargetAsync(IServiceProvider services, CatalogToolArguments reader, bool consult, CancellationToken cancellationToken)
    {
        var target = reader.GetString("target");
        var type = reader.GetString("targetType")?.ToLowerInvariant();

        if (target is null || type is null)
        {
            return (default, null, "give targetType and target.");
        }

        switch (type)
        {
            case "queue" when !consult:
                var queue = await ContactCenterSetupLookups.FindAsync(services.GetRequiredService<IActivityQueueManager>(), target, record => record.Name, cancellationToken);

                return queue is null
                    ? (default, null, $"no queue has the ID or name '{target}'.")
                    : (InteractionTransferTargetType.Queue, queue.ItemId, null);

            case "agent":
                var agent = await LiveCallTargets.FindAgentAsync(services, target, cancellationToken);

                return agent is null
                    ? (default, null, $"no agent has the ID or user name '{target}'.")
                    : (InteractionTransferTargetType.Agent, agent.ItemId, null);

            case "number":
                return services.GetRequiredService<IPhoneNumberService>().TryParse(target, null, out var parsedNumber)
                    ? (InteractionTransferTargetType.External, parsedNumber.Value, null)
                    : (default, null, "give the number with its country code, such as +17025550104.");

            default:
                return (default, null, consult ? "a consult goes to an agent or a number." : "targetType must be queue, agent or number.");
        }
    }

    private static string Consult(string action, WarmTransferResult result)
        => Json(new
        {
            succeeded = result.Succeeded,
            action,
            consultId = result.ConsultId,
            status = result.Status?.ToString(),
            message = result.Succeeded ? result.Reason : $"Nothing was done: {result.Reason}",
        });
}
