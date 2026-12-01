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
                "https://cdn.jsdelivr.net/npm/@crestapps/ai-chat-ui@2.0.0-preview.279/dist/ai-chat.min.js",
                "https://cdn.jsdelivr.net/npm/@crestapps/ai-chat-ui@2.0.0-preview.279/dist/ai-chat.js")
            .SetCdnIntegrity(
                "sha384-P95XFeTOlIKvCWTWr+mTF36rtN0d+i3J0anHn0M7guCACKfOTKI6ctIbbGwNrwU1",
                "sha384-TycaGooWYp7JSoZYTvF76/O7qRHhFYMEEzOybDp24SD7o1uJPR/nu7ec/c5UH/ag")
            .SetDependencies("vuejs:3", "signalr", "marked", "chart.js", "highlightjs", "dompurify", "realtime-audio", "chat-markers", "chat-image-carousel", "medium-zoom")
            .SetVersion("2.0.0");

        _manifest
            .DefineScript("AIChatWidgetApp")
            .SetUrl("~/CrestApps.OrchardCore.AI.Chat/scripts/ai-chat-widget.min.js", "~/CrestApps.OrchardCore.AI.Chat/scripts/ai-chat-widget.js")
            .SetCdn(
                "https://cdn.jsdelivr.net/npm/@crestapps/ai-chat-ui@2.0.0-preview.279/dist/ai-chat-widget.min.js",
                "https://cdn.jsdelivr.net/npm/@crestapps/ai-chat-ui@2.0.0-preview.279/dist/ai-chat-widget.js")
            .SetCdnIntegrity(
                "sha384-uT0mpKitZlrTz6c+rB2R0AsuI/WyUbrUNCBEUIe8kETDn1FnanpWt0R9Pp5Qi1wj",
                "sha384-NsgbVIVCPCQUGyd+ffYMbhtKt8wlzIDPBLE1oBF5Et0KmZyL1ujWVAGYL8ZyBuGY")
            .SetDependencies("AIChatApp")
            .SetVersion("2.0.0");

        _manifest
            .DefineStyle("AIChatApp")
            .SetUrl("~/CrestApps.OrchardCore.AI.Chat/css/ai-chat.min.css", "~/CrestApps.OrchardCore.AI.Chat/css/ai-chat.css")
            .SetCdn(
                "https://cdn.jsdelivr.net/npm/@crestapps/ai-chat-ui@2.0.0-preview.279/dist/ai-chat.min.css",
                "https://cdn.jsdelivr.net/npm/@crestapps/ai-chat-ui@2.0.0-preview.279/dist/ai-chat.css")
            .SetCdnIntegrity(
                "sha384-OjNqeV9EWXBSmVPRN+mt5ccSRObPSsGjAaYuORj3sWqr4r4MliMh83ZcamjSOntB",
                "sha384-oQjPbpFWsY0YQ35llRSjq/vbMPoURj1Fd6FgO/rV/zHXWVwXVccYNVytc+2EudBX")
            .SetDependencies("chat-image-carousel")
            .SetVersion("2.0.0");

        _manifest
            .DefineStyle("AIChatWidget")
            .SetUrl("~/CrestApps.OrchardCore.AI.Chat/css/ai-chat-widget.min.css", "~/CrestApps.OrchardCore.AI.Chat/css/ai-chat-widget.css")
            .SetCdn(
                "https://cdn.jsdelivr.net/npm/@crestapps/ai-chat-ui@2.0.0-preview.279/dist/chat-widget.min.css",
                "https://cdn.jsdelivr.net/npm/@crestapps/ai-chat-ui@2.0.0-preview.279/dist/chat-widget.css")
            .SetCdnIntegrity(
                "sha384-YamlVbK2pulM2OQDjJhOwoBE7IMLDkToYMqPtim4KJAfdWc0N8x4Lf/saNZOokvN",
                "sha384-IL3iAW+8091LPGMSPEwYWpUFRxFyhPwNIXhcA9u3dlAnwouLzJ41vzsvquiPdAJK")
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
