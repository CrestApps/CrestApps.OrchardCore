using System.Security.Claims;
using System.Text.Json;
using CrestApps.OrchardCore.Telephony.Services;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Telephony.AI;

/// <summary>
/// Asks the signed-in user's own soft phone to act on the call it shows: hang up, hold, resume, mute, unmute, send keypad
/// digits, transfer it to a number or extension, or merge the open calls into a conference. Like
/// <c>dialFromSoftPhone</c>, it sends the request to the phone (<see cref="SoftPhoneCallControlRequests"/>), which runs it
/// through the same commands as its buttons, so nothing happens when the soft phone is not open. Hold and mute must
/// happen there: some providers only do them in the browser.
/// </summary>
internal sealed class ControlMySoftPhoneCallTool : TelephonyToolBase
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "controlMySoftPhoneCall";

    private const int MaxDigits = 32;

    private const int MaxTargetLength = 64;

    private static readonly string[] _actions = ["hangup", "hold", "resume", "mute", "unmute", "digits", "transfer", "merge"];

    private static readonly JsonElement _jsonSchema = Schema(
    """
    {
      "type": "object",
      "properties": {
        "action": {
          "type": "string",
          "enum": ["hangup", "hold", "resume", "mute", "unmute", "digits", "transfer", "merge"],
          "description": "What to do with the call the soft phone shows. merge joins the open calls into a conference."
        },
        "digits": {
          "type": "string",
          "description": "For digits: the keypad digits to send, 0-9, * and #."
        },
        "target": {
          "type": "string",
          "description": "For transfer: the number with its country code, or the internal extension."
        },
        "isExtension": {
          "type": "boolean",
          "description": "For transfer: true when target is an internal extension."
        },
        "mode": {
          "type": "string",
          "enum": ["blind", "warm"],
          "description": "For transfer: blind hands the call over at once; warm lets the user speak to the destination first. Defaults to blind."
        }
      },
      "required": ["action"],
      "additionalProperties": false
    }
    """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Asks the calling user's own soft phone to hang up, hold, resume, mute or unmute the call it shows, send keypad digits, transfer it to a number or extension, or merge the open calls. Nothing happens when the soft phone is not open; the phone applies its usual checks.";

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

        var action = arguments.GetString("action")?.ToLowerInvariant();

        if (action is null || !_actions.Contains(action))
        {
            return $"Nothing was sent: action must be one of {string.Join(", ", _actions)}.";
        }

        var request = new SoftPhoneCallControlRequest { Action = action };

        if (action == "digits")
        {
            var digits = arguments.GetString("digits");

            if (digits is null || digits.Length > MaxDigits || digits.Any(digit => !char.IsAsciiDigit(digit) && digit is not '*' and not '#'))
            {
                return "Nothing was sent: digits must be up to 32 keypad digits: 0-9, * and #.";
            }

            request.Digits = digits;
        }
        else if (action == "transfer")
        {
            var target = arguments.GetString("target");

            if (target is null || target.Length > MaxTargetLength || target.Any(char.IsControl))
            {
                return "Nothing was sent: give the number or extension to transfer to in target.";
            }

            var mode = arguments.GetString("mode")?.ToLowerInvariant() ?? "blind";

            if (mode is not ("blind" or "warm"))
            {
                return "Nothing was sent: mode must be blind or warm.";
            }

            request.Target = target;
            request.IsExtension = arguments.GetBool("isExtension") == true;
            request.Mode = mode;
        }

        await services.GetRequiredService<SoftPhoneCallControlRequests>().RequestAsync(userId, request, cancellationToken);

        return Json(new
        {
            requested = action,
            note = "The request was sent to your own soft phone, which acts on the call it shows if it is open; nothing happens otherwise. The phone applies its usual checks, so a transfer the site does not allow is refused there. A warm transfer is completed or canceled in the phone's transfer panel.",
        });
    }
}
