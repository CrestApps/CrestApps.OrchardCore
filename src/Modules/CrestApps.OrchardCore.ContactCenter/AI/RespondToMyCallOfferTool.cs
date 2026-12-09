using CrestApps.OrchardCore.AI.Core.Catalogs;
using System.Security.Claims;
using System.Text.Json;
using CrestApps.OrchardCore.ContactCenter.Core;
using CrestApps.OrchardCore.ContactCenter.Core.Models;
using CrestApps.OrchardCore.ContactCenter.Core.Services;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.ContactCenter.AI;

/// <summary>
/// Answers the call ringing the signed-in agent now, as the soft phone's incoming card does: accept it, decline it (the
/// call goes back to its queue) or send it to voicemail, through <see cref="IContactCenterCallCommandService"/>. It acts
/// on the caller's own offer only.
/// </summary>
internal sealed class RespondToMyCallOfferTool : ContactCenterSetupToolBase
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "respondToMyCallOffer";

    private static readonly JsonElement _jsonSchema = Schema(
    """
    {
      "type": "object",
      "properties": {
        "action": {
          "type": "string",
          "enum": ["accept", "decline", "voicemail"],
          "description": "accept takes the call (the soft phone then connects it), decline sends it back to its queue, voicemail sends the caller to voicemail."
        }
      },
      "required": ["action"],
      "additionalProperties": false
    }
    """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Accepts, declines or sends to voicemail the call ringing the calling agent right now. Accepting needs the soft phone open to connect the call.";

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

        var action = new CatalogToolArguments(arguments).GetString("action")?.ToLowerInvariant();

        if (action is not ("accept" or "decline" or "voicemail"))
        {
            return "Nothing was done: action must be accept, decline or voicemail.";
        }

        var offers = services.GetServices<IPendingIncomingCallOfferService>().FirstOrDefault();
        var offer = offers is null ? null : await offers.GetForUserAsync(userId, cancellationToken);

        if (offer?.Context?.Properties is null ||
            !offer.Context.Properties.TryGetValue("reservationId", out var reservationId) ||
            string.IsNullOrEmpty(reservationId))
        {
            return "Nothing was done: no call is ringing you right now.";
        }

        using var workLease = services.GetRequiredService<IContactCenterFeatureWorkManager>().TryEnter(ContactCenterConstants.Feature.Voice);

        if (workLease is null)
        {
            return "Nothing was done: the contact center is not taking calls right now. Try again in a moment.";
        }

        var commands = services.GetRequiredService<IContactCenterCallCommandService>();
        var result = action switch
        {
            "accept" => await commands.AcceptInboundOfferAsync(reservationId, userId, cancellationToken),
            "decline" => await commands.DeclineInboundOfferAsync(reservationId, userId, cancellationToken),
            _ => await commands.DeclineInboundOfferToVoicemailAsync(reservationId, userId, cancellationToken),
        };

        return Json(new
        {
            succeeded = result.Succeeded,
            action,
            interactionId = result.InteractionId,
            message = !result.Succeeded
                ? $"Nothing was done: {result.Reason ?? "the call is no longer ringing you."}"
                : action switch
                {
                    "accept" => result.RequiresDeviceAnswer
                        ? "The call is yours; answer it on your soft phone to connect."
                        : "The call is yours and is being connected to your phone.",
                    "decline" => "The call went back to its queue.",
                    _ => "The caller was sent to voicemail.",
                },
        });
    }
}
