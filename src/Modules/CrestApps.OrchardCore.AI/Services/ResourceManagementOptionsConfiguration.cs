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
                "https://cdn.jsdelivr.net/npm/@crestapps/ai-chat-ui@2.0.0-preview.295/dist/ai-chat.min.js",
                "https://cdn.jsdelivr.net/npm/@crestapps/ai-chat-ui@2.0.0-preview.295/dist/ai-chat.js")
            .SetCdnIntegrity(
                "sha384-Vx4c2ybxA6Ov5d24roYaTh7X+WLk1TowgfZMN0YGaNTzgH38oNV/M4Ce686qupS9",
                "sha384-eJjWebjMMwpOQOqtSmpvudIyKaN6apBZ5PMyGAZzL8VWtpfQLPq046JlntjVKTiw")
            .SetDependencies("vuejs:3", "signalr", "marked", "chart.js", "highlightjs", "dompurify", "realtime-audio", "chat-markers", "chat-image-carousel", "medium-zoom")
            .SetVersion("2.0.0");

        _manifest
            .DefineScript("AIChatWidgetApp")
            .SetUrl("~/CrestApps.OrchardCore.AI.Chat/scripts/ai-chat-widget.min.js", "~/CrestApps.OrchardCore.AI.Chat/scripts/ai-chat-widget.js")
            .SetCdn(
                "https://cdn.jsdelivr.net/npm/@crestapps/ai-chat-ui@2.0.0-preview.295/dist/ai-chat-widget.min.js",
                "https://cdn.jsdelivr.net/npm/@crestapps/ai-chat-ui@2.0.0-preview.295/dist/ai-chat-widget.js")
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
                "https://cdn.jsdelivr.net/npm/@crestapps/ai-chat-ui@2.0.0-preview.295/dist/ai-chat.min.css",
                "https://cdn.jsdelivr.net/npm/@crestapps/ai-chat-ui@2.0.0-preview.295/dist/ai-chat.css")
            .SetCdnIntegrity(
                "sha384-SeSrUPvjDaRkEFWUaaVYg8hsX2UqVso2hJS/gYDL+IUiILpDWTGgdx1sEXR/qfL4",
                "sha384-+cANfLMJyU0rFR5zpaRXbZgkoiQZ5p4JalGoGCLpyRpuSnmza4jjvUWFnikAzfpV")
            .SetDependencies("chat-image-carousel")
            .SetVersion("2.0.0");

        _manifest
            .DefineStyle("AIChatWidget")
            .SetUrl("~/CrestApps.OrchardCore.AI.Chat/css/ai-chat-widget.min.css", "~/CrestApps.OrchardCore.AI.Chat/css/ai-chat-widget.css")
            .SetCdn(
                "https://cdn.jsdelivr.net/npm/@crestapps/ai-chat-ui@2.0.0-preview.295/dist/chat-widget.min.css",
                "https://cdn.jsdelivr.net/npm/@crestapps/ai-chat-ui@2.0.0-preview.295/dist/chat-widget.css")
            .SetCdnIntegrity(
                "sha384-993dsf069CkoQVKeSRk14ZN/sVathJdzFHJeiHoeR6Cy4hT0tgjEtvDbmDmSB+WD",
                "sha384-IhuBAcHwJpuJxKv2WQcruJiX36hhphObw/QvYWFOB0fKflk1VQtI74orPPFIme2A")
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
