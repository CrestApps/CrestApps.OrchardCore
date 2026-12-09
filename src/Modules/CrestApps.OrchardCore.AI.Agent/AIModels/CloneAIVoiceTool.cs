using System.Text.Json;
using CrestApps.Core.AI.Extensions;
using CrestApps.Core.AI.Models;
using CrestApps.Core.AI.Speech;
using CrestApps.OrchardCore.AI.Core;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Media;

namespace CrestApps.OrchardCore.AI.Agent.AIModels;

/// <summary>
/// Clones a voice from a recording in the media library, on a text-to-speech provider that clones voices, as the Voice
/// Library page's Clone does: the permission to manage AI deployments, a name and a recording of up to 10 MB.
/// </summary>
public sealed class CloneAIVoiceTool : AIFunction
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "cloneAIVoice";

    // The largest recording the Voice Library page takes.
    private const long MaxSampleBytes = 10 * 1024 * 1024;

    private static readonly JsonElement _jsonSchema = JsonSerializer.Deserialize<JsonElement>(
    """
    {
      "type": "object",
      "properties": {
        "deploymentName": { "type": "string", "description": "The text-to-speech deployment whose provider clones the voice, from listAIDeployments." },
        "name": { "type": "string", "description": "The new voice's name." },
        "language": { "type": "string", "description": "The voice's language, such as en-US." },
        "samplePath": { "type": "string", "description": "The media library path of the recording, up to 10 MB." }
      },
      "required": ["deploymentName", "name", "samplePath"],
      "additionalProperties": false
    }
    """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Clones a voice from a recording in the media library, on a provider that clones voices. The provider keeps the voice; choose it as a profile's or persona's voice.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _jsonSchema;

    /// <inheritdoc/>
    public override IReadOnlyDictionary<string, object> AdditionalProperties { get; } = new Dictionary<string, object> { ["Strict"] = false };

    /// <inheritdoc/>
    protected override async ValueTask<object> InvokeCoreAsync(AIFunctionArguments arguments, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(arguments);
        ArgumentNullException.ThrowIfNull(arguments.Services);

        var services = arguments.Services;

        if (!await AgentToolAuthorization.IsAuthorizedAsync(services, AIPermissions.ManageAIDeployments))
        {
            return AIToolCallerAuthorization.NotAllowedMessage;
        }

        arguments.TryGetFirstString("deploymentName", out var deploymentName);
        arguments.TryGetFirstString("name", out var name);
        arguments.TryGetFirstString("language", out var language);
        arguments.TryGetFirstString("samplePath", out var samplePath);

        if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(samplePath))
        {
            return "Nothing was cloned: give the voice's name and the media library path of a recording.";
        }

        var (_, library, error) = await VoiceLibraryLookup.FindAsync(services, deploymentName, cancellationToken);

        if (error is not null)
        {
            return $"Nothing was cloned: {error}";
        }

        if (library?.SupportsCloning != true)
        {
            return "Nothing was cloned: the provider of this deployment doesn't clone voices.";
        }

        var mediaFileStore = services.GetService<IMediaFileStore>();
        var info = mediaFileStore is null ? null : await mediaFileStore.GetFileInfoAsync(samplePath.Trim());

        if (info is null || info.IsDirectory)
        {
            return $"Nothing was cloned: there is no file '{samplePath.Trim()}' in the media library. Use listMediaFiles to find it.";
        }

        if (info.Length == 0 || info.Length > MaxSampleBytes)
        {
            return "Nothing was cloned: the recording must hold sound and be at most 10 MB.";
        }

        using var memory = new MemoryStream();

        await using (var stream = await mediaFileStore.GetFileStreamAsync(info))
        {
            await stream.CopyToAsync(memory, cancellationToken);
        }

        try
        {
            var voice = await library.CloneAsync(new VoiceCloneRequest
            {
                Name = name.Trim(),
                Language = string.IsNullOrWhiteSpace(language) ? null : language.Trim(),
                Samples = [new VoiceCloneSample { FileName = info.Name, ContentType = GetContentType(info.Name), Content = memory.ToArray() }],
            }, cancellationToken);

            return AgentToolResults.Json(new
            {
                cloned = true,
                voiceId = voice.Id,
                name = voice.Name,
                note = "Choose the voice by its id as a profile's or persona's voice.",
            });
        }
        catch (HttpRequestException ex)
        {
            return $"Nothing was cloned: the provider did not clone the voice: {ex.Message}";
        }
    }

    private static string GetContentType(string fileName)
        => Path.GetExtension(fileName)?.ToLowerInvariant() switch
        {
            ".mp3" => "audio/mpeg",
            ".wav" => "audio/wav",
            ".m4a" => "audio/mp4",
            ".ogg" => "audio/ogg",
            ".webm" => "audio/webm",
            _ => "application/octet-stream",
        };
}
