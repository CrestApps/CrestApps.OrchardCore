using CrestApps.Core.AI;
using CrestApps.Core.AI.Tooling;
using CrestApps.Core.AI.Tools;
using CrestApps.OrchardCore.AI.Tools;
using CrestApps.OrchardCore.Core.Throttling;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Environment.Shell.Configuration;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.AI;

/// <summary>
/// Keeps generated images in the tenant's media when the host's operator turns it on
/// (<c>CrestApps_AI:GeneratedImages:StoreInMedia</c>) and Orchard Core Media is on: <see cref="MediaGenerateImageTool"/>
/// replaces CrestApps.Core's <see cref="GenerateImageTool"/> under the same name, so profiles that use
/// <c>generate_image</c> keep it. The answer then shows an image from the site (or its media CDN), which the chat and the
/// site's image policy allow. Kept images are capped in size and per caller, and a daily sweep deletes them after the
/// retention period. Off by default: media files are public, so it would publish the images of private conversations.
/// </summary>
[RequireFeatures(OrchardCoreFeatureIds.Media)]
public sealed class GeneratedImagesMediaStartup : StartupBase
{
    private readonly IShellConfiguration _shellConfiguration;

    /// <summary>
    /// Initializes a new instance of the <see cref="GeneratedImagesMediaStartup"/> class.
    /// </summary>
    /// <param name="shellConfiguration">The tenant's configuration, which the host's operator controls.</param>
    public GeneratedImagesMediaStartup(IShellConfiguration shellConfiguration)
    {
        _shellConfiguration = shellConfiguration;
    }

    /// <summary>
    /// Runs after the module's main startup, which registers CrestApps.Core's tool, so this registration replaces it:
    /// the last tool registered under a name is the one resolved.
    /// </summary>
    public override int Order => 100;

    public override void ConfigureServices(IServiceCollection services)
    {
        var section = _shellConfiguration.GetSection(GeneratedImageMediaOptions.SectionName);

        // Without the operator's consent the package's tool stays: the images are the provider's.
        if (!section.GetValue<bool>(nameof(GeneratedImageMediaOptions.StoreInMedia)))
        {
            return;
        }

        services.Configure<GeneratedImageMediaOptions>(section);

        services.AddCoreAITool<MediaGenerateImageTool>(GenerateImageTool.TheName)
            .WithTitle("Generate Image")
            .WithDescription("Generates an image from a text description using an AI image generation model.")
            .WithPurpose(AIToolPurposes.ContentGeneration)
            .AnonymousSafe();

        // Each caller may generate, and so store, only so many images an hour, and so may the whole tenant.
        services
            .AddAttemptPolicy(GeneratedImageMediaOptions.AttemptPolicyName, GeneratedImageMediaOptions.DefaultAttemptLimit, GeneratedImageMediaOptions.DefaultAttemptWindow)
            .AddAttemptPolicy(GeneratedImageMediaOptions.TenantAttemptPolicyName, GeneratedImageMediaOptions.DefaultTenantAttemptLimit, GeneratedImageMediaOptions.DefaultAttemptWindow)
            .AddAttemptPolicyOverrides(_shellConfiguration.GetSection(CrestApps.OrchardCore.Throttling.AttemptLimitOptions.SectionName));

        services.AddJob<GeneratedImageRetentionJob>(GeneratedImageRetentionJob.Name, GeneratedImageRetentionJob.Describe)
            .ReplaceBackgroundTask(GeneratedImageRetentionJob.Name, "CrestApps.OrchardCore.AI.Tools.GeneratedImageRetentionBackgroundTask");
    }
}
