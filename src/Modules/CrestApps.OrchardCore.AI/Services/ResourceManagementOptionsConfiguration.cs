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
                "sha384-5dqbw9dA22X6tp3S7JtgtpeeBgbpPPAJmE47psRH/QuAs5Du7g9mQ15PcevFxxCD",
                "sha384-a6CPwBWymR14YpfEfZjRTvEx52X96wI64dN70z8GZi0VHkGlnM7g+8nOZ0AD5uFY")
            .SetDependencies("vuejs:3", "signalr", "marked", "chart.js", "highlightjs", "dompurify", "chat-output-guard", "realtime-audio", "chat-markers", "chat-image-carousel", "medium-zoom")
            .SetVersion("2.0.0");

        _manifest
            .DefineScript("AIChatWidgetApp")
            .SetUrl("~/CrestApps.OrchardCore.AI.Chat/scripts/ai-chat-widget.min.js", "~/CrestApps.OrchardCore.AI.Chat/scripts/ai-chat-widget.js")
            .SetCdn(
                AIChatUiCdn.DistUrl + "ai-chat-widget.min.js",
                AIChatUiCdn.DistUrl + "ai-chat-widget.js")
            .SetCdnIntegrity(
                "sha384-Ijp6bGffcPiO9XIPMCA5UFSiX2SfKNy0jY+2qkzxTwksZtPwa0ohcEH+OQ/1rOB5",
                "sha384-Usm6lLOfc22LeQbKA2RFtKtFYEaG2hd2QiBFyG5lL3cvLVsQBUf6JjiLkErf0li9")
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
                "sha384-8FMKNJ8DRLoLdS6rvWWvtnIKBIkTA9B3BDTZ7ZZnNbetYhmvTcDa9azbBdF7Sm4U",
                "sha384-VtagbNjT0EwOn17k3AkcJIim+TTueiqUwTwAO5d1gk7pP0HMJAfT44iGDwwRRuFu")
            .SetDependencies("chat-image-carousel")
            .SetVersion("2.0.0");

        _manifest
            .DefineStyle("AIChatWidget")
            .SetUrl("~/CrestApps.OrchardCore.AI.Chat/css/ai-chat-widget.min.css", "~/CrestApps.OrchardCore.AI.Chat/css/ai-chat-widget.css")
            .SetCdn(
                AIChatUiCdn.DistUrl + "chat-widget.min.css",
                AIChatUiCdn.DistUrl + "chat-widget.css")
            .SetCdnIntegrity(
                "sha384-uqAA2iuOXnW6nVvO+Jr4okDINLxD5KXZNuZs0ft/SbOwzP9NJTlXPPnHVPxSZpdr",
                "sha384-hhOmB8dyGHsNIHxnJwngxG8ZEgmNj1FLnOrX4N4IckTVHQm0dRY1Q3LdlgfQV1f8")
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
