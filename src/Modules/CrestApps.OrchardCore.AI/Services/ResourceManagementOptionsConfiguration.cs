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
                "sha384-XnbxGcPnIVgR+J1x2yuUT7ZhMALAEe5Ko9gdT4Q8U6p/YEe6MVjoIIKIlck310lq",
                "sha384-bLE4jA0hTSS0onfk0bNyvfClrg516zQKzN5IynHXHm5UFJubF8dgcoTUcZkAbY+3")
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
                "sha384-cNXdFzdmbWrQVrzPIKf7ej4el8AS4S9CPw/WI3AoWB1o7deNFoLayX/a412Njc8D",
                "sha384-2jRw/gZXGKGHyUPzU7UbUx/SVRSMSLgzWsrGnLadHMeXST1TNFMB1PUy5OrUe04Q")
            .SetDependencies("chat-image-carousel")
            .SetVersion("2.0.0");

        _manifest
            .DefineStyle("AIChatWidget")
            .SetUrl("~/CrestApps.OrchardCore.AI.Chat/css/ai-chat-widget.min.css", "~/CrestApps.OrchardCore.AI.Chat/css/ai-chat-widget.css")
            .SetCdn(
                AIChatUiCdn.DistUrl + "chat-widget.min.css",
                AIChatUiCdn.DistUrl + "chat-widget.css")
            .SetCdnIntegrity(
                "sha384-Ps8n2Q1rxMHzDZQGkvtOOmK1mL9OmLLXU5HCFVCueLZKbKn26L3rraVc4otavYNM",
                "sha384-Y3OYWrUM8dYnTn6vCpimt4Yx7/d0P1dXdaSe8pqZiHFZLk0Df/bXQRVRjufgmagL")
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
