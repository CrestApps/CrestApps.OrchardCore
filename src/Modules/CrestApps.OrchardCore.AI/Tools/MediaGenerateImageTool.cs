using System.Drawing;
using System.Globalization;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using CrestApps.Core;
using CrestApps.Core.AI.Clients;
using CrestApps.Core.AI.Completions;
using CrestApps.Core.AI.Deployments;
using CrestApps.Core.AI.Extensions;
using CrestApps.Core.AI.Models;
using CrestApps.Core.AI.Orchestration;
using CrestApps.Core.AI.Tools;
using CrestApps.Core.Models;
using CrestApps.OrchardCore.Core.Security;
using CrestApps.OrchardCore.Core.Throttling;
using CrestApps.OrchardCore.Throttling;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using OrchardCore.Media;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.AI.Tools;

#pragma warning disable MEAI001 // Image generation in Microsoft.Extensions.AI is experimental.

/// <summary>
/// Replaces CrestApps.Core's <see cref="GenerateImageTool"/> (<c>generate_image</c>) when the host's operator keeps
/// generated images in media (<see cref="GeneratedImageMediaOptions.StoreInMedia"/>) on a site with Orchard Core Media: it
/// asks the image model for the image's bytes and keeps them in the tenant's media, under
/// <see cref="MediaFolder"/>, so the answer shows an image from the site itself (or its media CDN) rather than from the
/// provider. The chat shows images only from the site and the hosts it lists, and the site's image policy allows only
/// those, so a provider-hosted image would show as a link; the provider's addresses also expire, and its inline data
/// would be passed back to the model as text.
/// </summary>
/// <remarks>
/// An image the provider returns only as an address, which some providers do whatever is asked, is written as that
/// address; the chat shows it as an image only when its host is listed under
/// <c>CrestApps_AI:Chat:ContentSecurityPolicy:ImageSources</c>.
/// </remarks>
public sealed class MediaGenerateImageTool : AIFunction
{
    /// <summary>
    /// The media folder generated images are kept in, one subfolder a month.
    /// </summary>
    public const string MediaFolder = "ai-generated-images";

    private static readonly JsonElement _jsonSchema = JsonSerializer.Deserialize<JsonElement>(
        """
        {
          "type": "object",
          "properties": {
            "prompt": {
              "type": "string",
              "description": "A detailed description of the image to generate."
            }
          },
          "required": ["prompt"],
          "additionalProperties": false
        }
        """);

    private static readonly Dictionary<string, string> _extensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ["image/png"] = ".png",
        ["image/jpeg"] = ".jpg",
        ["image/webp"] = ".webp",
        ["image/gif"] = ".gif",
    };

    /// <inheritdoc/>
    public override string Name => GenerateImageTool.TheName;

    /// <inheritdoc/>
    public override string Description => "Generates an image from a text description using an AI image generation model and returns it as markdown.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _jsonSchema;

    /// <inheritdoc/>
    public override IReadOnlyDictionary<string, object> AdditionalProperties { get; } = new Dictionary<string, object>
    {
        ["Strict"] = false,
    };

    /// <inheritdoc/>
    protected override async ValueTask<object> InvokeCoreAsync(AIFunctionArguments arguments, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(arguments);

        var logger = arguments.Services.GetRequiredService<ILogger<MediaGenerateImageTool>>();

        if (!arguments.TryGetFirstString("prompt", out var prompt))
        {
            return "Unable to find a 'prompt' argument in the arguments parameter.";
        }

        if (AIInvocationScope.Current?.ToolExecutionContext is not { } executionContext)
        {
            return "Image generation is not available. The AIToolExecutionContext is missing from the invocation context.";
        }

        var options = arguments.Services.GetService<IOptions<GeneratedImageMediaOptions>>()?.Value ?? new GeneratedImageMediaOptions();

        // Every image is stored, so each caller may generate only so many, and the tenant as a whole only so many more;
        // a refused call costs no model call.
        if (arguments.Services.GetService<IAttemptLimiter>() is { } attemptLimiter &&
            !await TryCountAsync(attemptLimiter, GetCallerKey(arguments.Services, AIInvocationScope.Current), cancellationToken))
        {
            return "The image generation limit has been reached. Try again later.";
        }

        try
        {
            var deployment = await arguments.Services.GetRequiredService<IAIDeploymentManager>()
                .ResolveSlotAsync(AIDeploymentSlotNames.Image, null, executionContext.ClientName, null, cancellationToken);

            if (deployment is null)
            {
                return "Image generation is not available. No image model deployment is configured.";
            }

            var generator = await arguments.Services.GetRequiredService<IAIClientFactory>()
                .CreateImageGeneratorAsync(deployment, builder => builder.UseUsageLabels(null, "ImageGeneration"));

            var response = await generator.GenerateAsync(
                new ImageGenerationRequest { Prompt = prompt },
                new ImageGenerationOptions
                {
                    ImageSize = new Size(1024, 1024),
                    ResponseFormat = ImageGenerationResponseFormat.Data,
                },
                cancellationToken);

            if (response?.Contents is not { Count: > 0 } contents)
            {
                return "No images were generated.";
            }

            var mediaFileStore = arguments.Services.GetRequiredService<IMediaFileStore>();
            var timeProvider = arguments.Services.GetService<TimeProvider>() ?? TimeProvider.System;
            var markdown = new StringBuilder();

            foreach (var content in contents)
            {
                var url = await GetImageUrlAsync(content, options, mediaFileStore, timeProvider, logger);

                if (!string.IsNullOrWhiteSpace(url))
                {
                    markdown.Append("![Generated Image](").Append(url).AppendLine(")").AppendLine();
                }
            }

            return markdown.Length == 0 ? "No images were generated." : markdown.ToString();
        }
        catch (NotSupportedException ex)
        {
            logger.LogWarning(ex, "Image generation is not supported by the configured provider.");

            return "Image generation is not supported by the configured AI provider.";
        }
        catch (Exception ex) when (!ex.IsFatal())
        {
            logger.LogError(ex, "Error during image generation.");

            return "An error occurred while generating the image.";
        }
    }

    // A refusal never costs the caller one of their images. The caller's count is looked at without taking it, then the
    // tenant's is taken (it is the one that must never let more through), and only then the caller's. Two calls racing for
    // a caller's last image can each take a tenant count while one of them is refused, which over-counts the tenant by one:
    // the tenant is never under-protected.
    private static async Task<bool> TryCountAsync(IAttemptLimiter attemptLimiter, string callerKey, CancellationToken cancellationToken)
    {
        if (!(await attemptLimiter.PeekAsync(GeneratedImageMediaOptions.AttemptPolicyName, callerKey, cancellationToken)).Allowed)
        {
            return false;
        }

        if (!(await attemptLimiter.AcquireAsync(GeneratedImageMediaOptions.TenantAttemptPolicyName, "tenant", cancellationToken)).Allowed)
        {
            return false;
        }

        return (await attemptLimiter.AcquireAsync(GeneratedImageMediaOptions.AttemptPolicyName, callerKey, cancellationToken)).Allowed;
    }

    // A signed-in user is counted by the user, anyone else by the network the request came from. Work with no request (a
    // workflow, a background or relayed chat) is counted by the run it belongs to: its chat session, its interaction, or
    // its profile. Only a run that names none of them shares the tenant's one background count.
    private static string GetCallerKey(IServiceProvider services, AIInvocationContext invocation)
    {
        if (services.GetService<IHttpContextAccessor>()?.HttpContext is not { } httpContext)
        {
            if (invocation?.ChatSession?.SessionId is { Length: > 0 } sessionId)
            {
                return "session:" + sessionId;
            }

            if (invocation?.ChatInteraction?.ItemId is { Length: > 0 } interactionId)
            {
                return "interaction:" + interactionId;
            }

            if (invocation?.ChatSession?.ProfileId is { Length: > 0 } profileId)
            {
                return "profile:" + profileId;
            }

            if (invocation?.ToolExecutionContext?.Resource is CatalogItem { ItemId: { Length: > 0 } resourceId } resource)
            {
                return resource.GetType().Name + ":" + resourceId;
            }

            return "background";
        }

        // A caller with a key that stands for no one is counted by their network, as a visitor is: the key is shared.
        return ToolCallerIdentity.IsSignedIn(httpContext.User) &&
            httpContext.User.FindFirstValue(ClaimTypes.NameIdentifier) is { Length: > 0 } userId
                ? "user:" + userId
                : "network:" + ClientNetworkKey.NetworkOnly(httpContext);
    }

    private static async Task<string> GetImageUrlAsync(AIContent content, GeneratedImageMediaOptions options, IMediaFileStore mediaFileStore, TimeProvider timeProvider, ILogger logger)
    {
        if (content is DataContent data && !data.Data.IsEmpty)
        {
            if (data.MediaType is null || !_extensions.TryGetValue(data.MediaType, out var extension))
            {
                logger.LogWarning("A generated image of type '{MediaType}' was not kept: only PNG, JPEG, WebP and GIF images are.", data.MediaType);

                return null;
            }

            if (options.MaxImageBytes > 0 && data.Data.Length > options.MaxImageBytes)
            {
                logger.LogWarning("A generated image of {Length} bytes was not kept: the limit is {MaxImageBytes} bytes.", data.Data.Length, options.MaxImageBytes);

                return null;
            }

            // A folder a month keeps the folder listable; the name is a random id, so an image's address can't be guessed.
            var now = timeProvider.GetUtcNow();
            var path = string.Create(CultureInfo.InvariantCulture, $"{MediaFolder}/{now:yyyy}/{now:MM}/{UniqueId.GenerateId()}{extension}");

            using var stream = new MemoryStream(data.Data.ToArray(), writable: false);

            var storedPath = await mediaFileStore.CreateFileFromStreamAsync(path, stream);

            return mediaFileStore.MapPathToPublicUrl(storedPath ?? path);
        }

        // The provider returned an address only. It is written as is; the chat shows it as an image only from a host the
        // site lists.
        if (content is UriContent uri && uri.Uri is { } address && (address.Scheme == Uri.UriSchemeHttps || address.Scheme == Uri.UriSchemeHttp))
        {
            return address.ToString();
        }

        return null;
    }
}

#pragma warning restore MEAI001
