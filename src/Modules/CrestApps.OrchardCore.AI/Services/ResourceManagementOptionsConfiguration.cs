using Microsoft.Extensions.Options;
using OrchardCore.ResourceManagement;

namespace CrestApps.OrchardCore.AI.Services;

internal sealed class ResourceManagementOptionsConfiguration : IConfigureOptions<ResourceManagementOptions>
{
    private static readonly ResourceManifest _manifest;

    static ResourceManagementOptionsConfiguration()
    {
        _manifest = new ResourceManifest();

        _manifest
            .DefineScript("AIChatApp")
            .SetUrl("~/CrestApps.OrchardCore.AI.Chat/scripts/ai-chat.min.js", "~/CrestApps.OrchardCore.AI.Chat/scripts/ai-chat.js")
            .SetCdn(
                AIChatUiCdn.DistUrl + "ai-chat.min.js",
                AIChatUiCdn.DistUrl + "ai-chat.js")
            .SetCdnIntegrity(
                "sha384-DPlRPduWfu0uKqElJb2ON6LEMrDnEgwNTq3ZUi3uWWA2qzxLJVIPvgn70jXHkZMw",
                "sha384-FmstPRamnnSRgJvqHFRAnwNSm5NZzbnwUiGvuL2jsULxACCdQorK/T8U8duj0Dwr")
            .SetDependencies("vuejs:3", "signalr", "marked", "chart.js", "highlightjs", "dompurify", "realtime-audio", "chat-markers", "chat-image-carousel", "medium-zoom")
            .SetVersion("2.0.0");

        _manifest
            .DefineScript("AIChatWidgetApp")
            .SetUrl("~/CrestApps.OrchardCore.AI.Chat/scripts/ai-chat-widget.min.js", "~/CrestApps.OrchardCore.AI.Chat/scripts/ai-chat-widget.js")
            .SetCdn(
                AIChatUiCdn.DistUrl + "ai-chat-widget.min.js",
                AIChatUiCdn.DistUrl + "ai-chat-widget.js")
            .SetCdnIntegrity(
                "sha384-So9SJijDXCVcez0rZ4scpgkb0r4afkMvl/BLE/BSWy+jy0TdnQcbA7Zx7/i5a5hz",
                "sha384-4SFZGP4wXI2X6dCbRYraLN0/wD6eju0SHjLTd6t6aBnDibPyZM9lbaPgN+1WzH3V")
            // No dependency on AIChatApp: the widget script needs the chat app only once the page has loaded, so it can
            // load in the head and restore the widget's saved state before the first paint while the chat app and
            // its libraries stay at the foot. Pages that show a widget register AIChatApp themselves.
            .SetVersion("2.0.0");

        _manifest
            .DefineStyle("AIChatApp")
            .SetUrl("~/CrestApps.OrchardCore.AI.Chat/css/ai-chat.min.css", "~/CrestApps.OrchardCore.AI.Chat/css/ai-chat.css")
            .SetCdn(
                AIChatUiCdn.DistUrl + "ai-chat.min.css",
                AIChatUiCdn.DistUrl + "ai-chat.css")
            .SetCdnIntegrity(
                "sha384-vGYRI9LUwv/P6cGSbBrlm3j4o+kXUan8qU3O5Kzy6kroUeA5OHMx1Tmqeqrj2R5z",
                "sha384-WCuVr68TByVGE/9DdO2EZXx2tVHNNpEl4qFWyvHp+fKCJ1ZGwFHNn8PfAoqjqSzW")
            .SetDependencies("chat-image-carousel")
            .SetVersion("2.0.0");

        _manifest
            .DefineStyle("AIChatWidget")
            .SetUrl("~/CrestApps.OrchardCore.AI.Chat/css/ai-chat-widget.min.css", "~/CrestApps.OrchardCore.AI.Chat/css/ai-chat-widget.css")
            .SetCdn(
                AIChatUiCdn.DistUrl + "chat-widget.min.css",
                AIChatUiCdn.DistUrl + "chat-widget.css")
            .SetCdnIntegrity(
                "sha384-mOYFtv2GDRQl1X+mbCDi2g3BDPt9LqKsJ/sA0ttmX3dK/8z967QlDllL17BlaOY4",
                "sha384-LTRA6gDcKb4IgHFMnPCVfxec4UO/LYMdK1vvzCOZlQaB4plQhYKVRQqsOhexMxCy")
            .SetVersion("2.0.0");

        _manifest
            .DefineStyle("SpeechToText")
            .SetUrl("~/CrestApps.OrchardCore.AI.Chat/css/speech-to-text.min.css", "~/CrestApps.OrchardCore.AI.Chat/css/speech-to-text.css")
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
