using CrestApps.OrchardCore.AI.Core.Catalogs;
using System.Security.Claims;
using System.Text.Json;
using CrestApps.OrchardCore.ContactCenter.Core;
using CrestApps.OrchardCore.ContactCenter.Core.Models;
using CrestApps.OrchardCore.ContactCenter.Core.Services;
using CrestApps.OrchardCore.ContactCenter.Services;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.ContactCenter.AI;

/// <summary>
/// Sets the signed-in agent's own voicemail greeting from an audio file in the media library, or clears it, as the My
/// Voicemail Greeting page does, through <see cref="AgentVoicemailGreetings"/>. It needs Sign into queues and the
/// caller's own agent profile; the file must be one the caller may use in the media library.
/// </summary>
internal sealed class SetMyVoicemailGreetingTool : ContactCenterSetupToolBase
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "setMyVoicemailGreeting";

    private static readonly JsonElement _jsonSchema = Schema(
    """
    {
      "type": "object",
      "properties": {
        "mediaPath": {
          "type": "string",
          "description": "The audio file in the media library, such as greetings/ana.mp3 (mp3, wav or ogg, at most 20 MB)."
        },
        "clear": {
          "type": "boolean",
          "description": "true removes the recorded greeting, so callers hear the default one."
        }
      },
      "required": [],
      "additionalProperties": false
    }
    """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Sets the calling agent's own voicemail greeting from an audio file in the media library, or clears it so callers hear the default greeting.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _jsonSchema;

    /// <inheritdoc/>
    protected override Permission Permission => ContactCenterPermissions.SignIntoQueues;

    /// <inheritdoc/>
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        var userId = ContactCenterOperationsSupport.GetUserId(user);
        var agents = services.GetRequiredService<IAgentProfileManager>();
        var agent = userId is null ? null : await agents.FindByUserIdAsync(userId, cancellationToken);

        if (agent is null)
        {
            return "Nothing was saved: you have no contact center agent profile yet. Open My Voicemail Greeting once to get one.";
        }

        var reader = new CatalogToolArguments(arguments);
        var provisioning = services.GetRequiredService<IVoiceMediaProvisioningService>();
        var copies = services.GetRequiredService<IVoiceMediaCopyRecorder>();

        if (reader.GetBool("clear") == true)
        {
            await AgentVoicemailGreetings.ClearAsync(agents, provisioning, copies, agent, cancellationToken);

            return Json(new { cleared = true, message = "Your recorded greeting was removed. Callers hear the default greeting." });
        }

        var mediaPath = reader.GetString("mediaPath");

        if (mediaPath is null)
        {
            return "Nothing was saved: give the audio file's mediaPath, or clear true to remove the greeting.";
        }

        if (!provisioning.CanUpload)
        {
            return "Nothing was saved: audio greetings are unavailable because no media storage and no telephony provider that hosts media is set up.";
        }

        var (audio, error) = await SaveVoiceMediaTool.FindAudioAsync(services, user, mediaPath);

        if (audio is null)
        {
            return $"Nothing was saved: {error}";
        }

        if (audio.Length > AgentVoicemailGreetings.MaxGreetingBytes)
        {
            return "Nothing was saved: the greeting is too large. It must be 20 MB or less.";
        }

        if (!AgentVoicemailGreetings.AllowedContentTypes.Contains(audio.ContentType, StringComparer.OrdinalIgnoreCase))
        {
            return "Nothing was saved: use an mp3, wav or ogg file.";
        }

        VoiceMediaStoreResult result;

        await using (var stream = await audio.Store.GetFileStreamAsync(audio.Path))
        {
            result = await AgentVoicemailGreetings.SaveAsync(agents, provisioning, copies, agent, stream, audio.ContentType, VoiceMediaUploadFormat.Resolve(audio.Path, audio.ContentType), cancellationToken);
        }

        if (!result.Succeeded)
        {
            return "Nothing was saved: the greeting could not be uploaded. Try again later.";
        }

        return Json(new
        {
            saved = audio.Path,
            message = result.ProviderUploadFailed
                ? $"Your greeting was saved, but {result.ProviderName} did not accept a copy yet. It is sent to the provider when a caller next reaches your voicemail."
                : "Your voicemail greeting was saved.",
        });
    }
}
