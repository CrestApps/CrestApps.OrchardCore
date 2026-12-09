using System.Security.Claims;
using System.Text.Json;
using CrestApps.OrchardCore.Telephony.Models;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Telephony.AI;

/// <summary>
/// Lists the signed-in user's own recent calls and voicemails, newest first, as the soft phone's history and voicemail
/// tabs do, with each voicemail's read state and the unread voicemail count. It reads the caller's own history only.
/// </summary>
internal sealed class ListMySoftPhoneHistoryTool : TelephonyToolBase
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "listMySoftPhoneHistory";

    /// <summary>
    /// The most entries one call returns, as the soft phone's history panel reads.
    /// </summary>
    internal const int MaxEntries = 200;

    private static readonly JsonElement _jsonSchema = Schema(
    """
    {
      "type": "object",
      "properties": {
        "voicemailsOnly": {
          "type": "boolean",
          "description": "Only voicemails."
        },
        "count": {
          "type": "integer",
          "minimum": 1,
          "maximum": 200,
          "description": "How many recent entries to read, 25 when not given."
        }
      },
      "required": [],
      "additionalProperties": false
    }
    """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Lists the signed-in user's own recent soft-phone calls and voicemails, newest first, with direction, the other party, outcome, duration, whether a voicemail was read, and the unread voicemail count. Times are in the user's time zone.";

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
            return "The soft phone keeps no call history on this site.";
        }

        var count = Math.Clamp(arguments.GetInt("count") ?? 25, 1, MaxEntries);
        var voicemailsOnly = arguments.GetBool("voicemailsOnly") == true;
        var recent = await store.GetRecentAsync(userId, count, cancellationToken);
        var localClock = services.GetService<ILocalClock>();
        var items = new List<object>();

        foreach (var entry in recent.Where(entry => !voicemailsOnly || entry.IsVoicemail))
        {
            items.Add(new
            {
                id = entry.InteractionId,
                callId = entry.CallId,
                direction = entry.Direction.ToString(),
                from = entry.From,
                to = entry.To,
                extension = entry.IsExtension ? entry.ExtensionNumber : null,
                outcome = entry.Outcome.ToString(),
                started = await ToLocalAsync(localClock, entry.StartedUtc),
                ended = await ToLocalAsync(localClock, entry.EndedUtc),
                durationSeconds = (int)Math.Round(entry.DurationSeconds),
                voicemail = entry.IsVoicemail,
                read = entry.IsVoicemail ? entry.VoicemailReadUtc.HasValue : (bool?)null,
            });
        }

        return Json(new
        {
            items,
            unreadVoicemails = await store.GetUnreadVoicemailCountAsync(userId, cancellationToken),
        });
    }
}
