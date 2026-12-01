using CrestApps.Core.AI;
using CrestApps.Core.AI.Tooling;
using CrestApps.Core.AI.Tools;
using CrestApps.OrchardCore.AI.Tools;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.AI;

/// <summary>
/// Keeps generated images in the tenant's media when Orchard Core Media is on: <see cref="MediaGenerateImageTool"/>
/// replaces CrestApps.Core's <see cref="GenerateImageTool"/> under the same name, so profiles that use
/// <c>generate_image</c> keep it. The answer then shows an image from the site (or its media CDN), which the chat and the
/// site's image policy allow, instead of a provider address that expires and that they refuse.
/// </summary>
[RequireFeatures(OrchardCoreFeatureIds.Media)]
public sealed class GeneratedImagesMediaStartup : StartupBase
{
    /// <summary>
    /// Runs after the module's main startup, which registers CrestApps.Core's tool, so this registration replaces it:
    /// the last tool registered under a name is the one resolved.
    /// </summary>
    public override int Order => 100;

    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddCoreAITool<MediaGenerateImageTool>(GenerateImageTool.TheName)
            .WithTitle("Generate Image")
            .WithDescription("Generates an image from a text description using an AI image generation model.")
            .WithPurpose(AIToolPurposes.ContentGeneration);
    }
}
