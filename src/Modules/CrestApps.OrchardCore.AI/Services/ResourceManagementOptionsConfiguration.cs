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
                "sha384-fI+Fg2WKa+YxI2oiXqHlx1sGAq71xe7cAm32bbwe1I21jYlA2ToR+sLLOSEz0M2D",
                "sha384-wjdckG6GMr1Qw28oe1WTtwje23eWtw1cP2oiwOukW7e02M3P6OoGdtRCxUL2Dfvd")
            .SetDependencies("vuejs:3", "signalr", "marked", "chart.js", "highlightjs", "dompurify", "chat-output-guard", "realtime-audio", "chat-markers", "chat-image-carousel", "chat-queue", "medium-zoom")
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
                "sha384-XFcWvlKAlJ1Ckozxc/Q7YIqd94P+lJL/cObweCOaS9TCczYGdxtr2SU2OYYEiQoP",
                "sha384-K9zOYO2E7d+6x4TxG4P0GUjQvKhx3dd+4YOjCWTZ2p7gCv9JZ6VGV9s/ENJIGXKx")
            .SetDependencies("chat-image-carousel")
            .SetVersion("2.0.0");

        _manifest
            .DefineStyle("AIChatWidget")
            .SetUrl("~/CrestApps.OrchardCore.AI.Chat/css/ai-chat-widget.min.css", "~/CrestApps.OrchardCore.AI.Chat/css/ai-chat-widget.css")
            .SetCdn(
                AIChatUiCdn.DistUrl + "chat-widget.min.css",
                AIChatUiCdn.DistUrl + "chat-widget.css")
            .SetCdnIntegrity(
                "sha384-punDt8StSctpK4icwJMoQj2b7goFl/1EBG8YDzSjRukOS6bAE97JdQ0WVGMsFFdS",
                "sha384-4x/Bn88tW/0EiSarePF1Fw9uEGCMaU7hzUQFRvBAIF2MMT6fZad0zJUHH8bopBan")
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
