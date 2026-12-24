using Microsoft.Extensions.Options;
using OrchardCore.ResourceManagement;

namespace CrestApps.OrchardCore.AI.Chat.Interactions.Services;

internal sealed class ResourceManagementOptionsConfiguration : IConfigureOptions<ResourceManagementOptions>
{
    private static readonly ResourceManifest _manifest;

    static ResourceManagementOptionsConfiguration()
    {
        _manifest = new ResourceManifest();

        _manifest
            .DefineScript("ChatInteractionApp")
            .SetUrl("~/CrestApps.OrchardCore.AI.Chat.Interactions/scripts/chat-interaction.min.js", "~/CrestApps.OrchardCore.AI.Chat.Interactions/scripts/chat-interaction.js")
            .SetCdn(
                AIChatUiCdn.DistUrl + "chat-interaction.min.js",
                AIChatUiCdn.DistUrl + "chat-interaction.js")
            .SetCdnIntegrity(
                "sha384-cYc9bL88/dvR/Cei1pcqGUdvDbqeSgV7oqEflUvIAU5qENyxrAgVSEbyufPEw+nt",
                "sha384-51kNvMpV0QxLD4F1YE0C4NsibEZ7e/za7edxvBi+0PwzTCLcdQlyT6KvluKULjnr")
            .SetDependencies("vuejs:3", "signalr", "marked", "chart.js", "highlightjs", "dompurify", "chat-output-guard", "realtime-audio", "chat-markers", "chat-image-carousel", "chat-queue", "medium-zoom")
            .SetVersion("2.0.0");

        _manifest
            .DefineScript("ProfileBuilderApp")
            .SetUrl("~/CrestApps.OrchardCore.AI.Chat.Interactions/scripts/profile-builder.min.js", "~/CrestApps.OrchardCore.AI.Chat.Interactions/scripts/profile-builder.js")
            .SetDependencies("ChatInteractionApp")
            .SetVersion("1.0.0");
    }

    /// <summary>
    /// Configures the .
    /// </summary>
    /// <param name="options">The options.</param>
    public void Configure(ResourceManagementOptions options)
    {
        options.ResourceManifests.Add(_manifest);
    }
}
