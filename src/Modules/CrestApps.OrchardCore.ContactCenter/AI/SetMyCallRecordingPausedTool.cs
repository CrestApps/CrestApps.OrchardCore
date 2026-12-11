using CrestApps.OrchardCore.AI.Core.Catalogs;
using System.Security.Claims;
using System.Text.Json;
using CrestApps.OrchardCore.ContactCenter.Core;
using CrestApps.OrchardCore.ContactCenter.Core.Models;
using CrestApps.OrchardCore.ContactCenter.Core.Services;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Security.Permissions;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.ContactCenter.AI;

/// <summary>
/// Pauses or resumes recording on the signed-in agent's own live call, as the agent workspace's secure pause does,
/// through <see cref="IAgentRecordingControlService"/>: it needs Secure pause recording, refuses when the site does not
/// let agents pause, asks for a reason when the site requires one, and the recording resumes by itself after the site's
/// longest pause.
/// </summary>
internal sealed class SetMyCallRecordingPausedTool : ContactCenterSetupToolBase
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "setMyCallRecordingPaused";

    private static readonly JsonElement _jsonSchema = Schema(
    """
    {
      "type": "object",
      "properties": {
        "paused": {
          "type": "boolean",
          "description": "true pauses the recording of the user's own live call, false resumes it."
        },
        "reason": {
          "type": "string",
          "description": "Why the recording is paused, such as card number read out. Some sites require it."
        }
      },
      "required": ["paused"],
      "additionalProperties": false
    }
    """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Pauses or resumes recording on the calling agent's own live call, for example while a card number is read out. The site may require a reason, and resumes a long pause by itself.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _jsonSchema;

    /// <inheritdoc/>
    protected override Permission Permission => ContactCenterPermissions.SecurePauseRecording;

    /// <inheritdoc/>
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        var userId = ContactCenterOperationsSupport.GetUserId(user);

        if (userId is null)
        {
            return NotAllowedMessage;
        }

        var reader = new CatalogToolArguments(arguments);

        if (reader.GetBool("paused") is not { } paused)
        {
            return "Nothing was changed: give paused, true or false.";
        }

        var control = services.GetServices<IAgentRecordingControlService>().FirstOrDefault();

        if (control is null)
        {
            return "Nothing was changed: call recording control is not available on this site.";
        }

        var (_, interaction, error) = await MyContactCenterCall.FindAsync(services, userId, cancellationToken);

        if (interaction is null)
        {
            return $"Nothing was changed: {error}";
        }

        var result = paused
            ? await control.PauseAsync(interaction.ItemId, userId, user, reader.GetString("reason"), cancellationToken)
            : await control.ResumeAsync(interaction.ItemId, userId, user, cancellationToken);

        var settings = (await services.GetRequiredService<ISiteService>().GetSiteSettingsAsync())?.GetOrCreate<ContactCenterRecordingSettings>();
        var maxPause = Math.Clamp(settings?.MaxSecurePauseSeconds ?? 0, 0, ContactCenterRecordingSettings.MaxSecurePauseSecondsLimit);

        return Json(new
        {
            succeeded = result.Succeeded,
            paused = result.IsPaused,
            outcomeUnknown = result.OutcomeUnknown,
            message = result.Succeeded
                ? (result.IsPaused
                    ? (maxPause > 0 ? $"The recording is paused. It resumes by itself after {maxPause} seconds if you do not resume it." : "The recording is paused until you resume it.")
                    : "The recording is running again.")
                : $"Nothing was changed: {result.Reason}",
        });
    }
}
