using System.Security.Claims;
using System.Text.Json;
using CrestApps.OrchardCore.Telephony.Models;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Telephony.AI;

/// <summary>
/// Marks one or all of the signed-in user's own voicemails as read, as the soft phone's voicemail tab does. Only the
/// caller's own inbox is read and changed.
/// </summary>
internal sealed class MarkMyVoicemailsReadTool : TelephonyToolBase
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "markMyVoicemailsRead";

    private static readonly JsonElement _jsonSchema = Schema(
    """
    {
      "type": "object",
      "properties": {
        "callId": {
          "type": "string",
          "description": "The voicemail to mark, by its callId from listMySoftPhoneHistory. Leave out to mark every voicemail read."
        }
      },
      "required": [],
      "additionalProperties": false
    }
    """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Marks one of the signed-in user's own voicemails as read, or all of them, and returns the unread count left.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _jsonSchema;

    /// <inheritdoc/>
    protected override Permission Permission => TelephonyPermissions.UseSoftPhone;

    /// <inheritdoc/>
    protected override async Task<object> InvokeAsync(Arguments arguments, IServiceProvider services, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        var userId = user.FindFirstValue(ClaimTypes.NameIdentifier);

        if (string.IsNullOrEmpty(userId))
        {
            return NotAllowedMessage;
        }

        var store = services.GetService<ITelephonyInteractionStore>();

        if (store is null)
        {
            return "Nothing was marked: the soft phone keeps no voicemail on this site.";
        }

        var now = services.GetRequiredService<IClock>().UtcNow;
        var callId = arguments.GetString("callId");
        var marked = 0;

        if (callId is null)
        {
            marked = await store.MarkAllVoicemailsReadAsync(userId, now, cancellationToken);
        }
        else
        {
            var voicemail = await store.FindByCallIdAsync(userId, callId, cancellationToken);

            if (voicemail is null || !voicemail.IsVoicemail)
            {
                return $"Nothing was marked: no voicemail in your inbox has the call id '{callId}'. Use listMySoftPhoneHistory to find it.";
            }

            await store.MarkVoicemailReadAsync(userId, callId, now, cancellationToken);
            marked = 1;
        }

        return Json(new
        {
            marked,
            unreadVoicemails = await store.GetUnreadVoicemailCountAsync(userId, cancellationToken),
        });
    }
}
