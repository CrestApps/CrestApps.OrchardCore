using System.Globalization;
using System.Text.Json.Nodes;
using CrestApps.OrchardCore.AI.Chat.Services;
using CrestApps.OrchardCore.AI.Core.Services;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Html;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using OrchardCore.ContentManagement;
using OrchardCore.DisplayManagement.Implementation;
using OrchardCore.DisplayManagement.Shapes;
using AIChatStartup = CrestApps.OrchardCore.AI.Chat.Startup;
using ChatInteractionsStartup = CrestApps.OrchardCore.AI.Chat.Interactions.Startup;

namespace CrestApps.OrchardCore.Tests.Modules.AI.Chat;

/// <summary>
/// SEC-A16: chat output is rendered as Markdown, so model output could load a URL that carries the conversation. The chat
/// scripts' sanitizer shows only the images of the site and of the hosts it is given, and a site can opt in to a policy on
/// the pages that render chat. The policy is sent when a shape that renders chat is displayed, a cached one included, and
/// the hosts it allows are the ones the chat is told to show images from.
/// </summary>
public sealed class ChatImageContentSecurityPolicyTests
{
    [Fact]
    public void Apply_ByDefault_SendsNothing()
    {
        var httpContext = new DefaultHttpContext();

        CreatePolicy(new ChatImageContentSecurityPolicyOptions()).Apply(httpContext);

        Assert.False(httpContext.Response.Headers.ContainsKey("Content-Security-Policy"));
    }

    [Fact]
    public void Apply_WhenTurnedOn_LimitsImagesAndMedia()
    {
        var options = new ChatImageContentSecurityPolicyOptions { Enabled = true };
        options.ImageSources.Add("https://cdn.example.com");
        options.ImageSources.Add("https://evil.example; script-src *");
        var httpContext = new DefaultHttpContext();

        CreatePolicy(options).Apply(httpContext);

        Assert.Equal(
            "img-src 'self' data: blob: https://cdn.example.com; media-src 'self' data: blob: https://cdn.example.com",
            httpContext.Response.Headers.ContentSecurityPolicy.ToString());
    }

    [Fact]
    public void Apply_WhenTurnedOn_AllowsTheMediaCdn()
    {
        var options = new ChatImageContentSecurityPolicyOptions { Enabled = true, MediaCdnBaseUrl = "https://media.example.net/tenant-a/" };
        var httpContext = new DefaultHttpContext();

        CreatePolicy(options).Apply(httpContext);

        Assert.Equal(
            "img-src 'self' data: blob: https://media.example.net; media-src 'self' data: blob: https://media.example.net",
            httpContext.Response.Headers.ContentSecurityPolicy.ToString());
    }

    [Fact]
    public void Apply_KeepsThePolicyTheSiteAlreadySends_AndAddsItsOwnOnce()
    {
        var httpContext = new DefaultHttpContext();
        httpContext.Response.Headers.ContentSecurityPolicy = "frame-ancestors 'self'";
        var policy = CreatePolicy(new ChatImageContentSecurityPolicyOptions { Enabled = true });

        policy.Apply(httpContext);
        policy.Apply(httpContext);

        Assert.Equal(["frame-ancestors 'self'", "img-src 'self' data: blob:; media-src 'self' data: blob:"], httpContext.Response.Headers.ContentSecurityPolicy.ToArray());
    }

    [Fact]
    public void Apply_AfterTheResponseStarted_LogsThatThePageWentWithoutIt()
    {
        var httpContext = new DefaultHttpContext();
        httpContext.Features.Set<IHttpResponseFeature>(new StartedResponseFeature());
        var logger = new Mock<ILogger<ChatImageContentSecurityPolicy>>();
        logger.Setup(l => l.IsEnabled(It.IsAny<LogLevel>())).Returns(true);

        new ChatImageContentSecurityPolicy(Options.Create(new ChatImageContentSecurityPolicyOptions { Enabled = true }), logger.Object).Apply(httpContext);

        logger.Verify(l => l.Log(LogLevel.Warning, It.IsAny<EventId>(), It.IsAny<It.IsAnyType>(), null, It.IsAny<Func<It.IsAnyType, Exception, string>>()), Times.Once);
        Assert.False(httpContext.Response.Headers.ContainsKey("Content-Security-Policy"));
    }

    [Fact]
    public void AllowedImageHosts_AreTheHostsOfTheSourcesAndOfTheMediaCdn()
    {
        var options = new ChatImageContentSecurityPolicyOptions { MediaCdnBaseUrl = "https://Media.Example.net:8443/tenant-a/" };
        options.ImageSources.Add("https://tile.openstreetmap.org");
        options.ImageSources.Add("https://*.images.example.com/path");
        options.ImageSources.Add("avatars.example.org");
        options.ImageSources.Add("https:");
        options.ImageSources.Add("*");
        options.ImageSources.Add("'self'");
        options.ImageSources.Add("ftp://files.example.com");
        options.ImageSources.Add("https://evil.example; script-src *");

        var hosts = CreatePolicy(options).AllowedImageHosts;

        Assert.Equal(["tile.openstreetmap.org", "*.images.example.com", "avatars.example.org", "media.example.net:8443"], hosts);
    }

    [Fact]
    public async Task ShapeEvents_ACachedChatShape_StillSendsThePolicy()
    {
        var httpContext = new DefaultHttpContext();
        var events = CreateShapeEvents(httpContext, enabled: true);

        // Orchard Core serves a cached shape's HTML instead of running its view, so the view can't send the header.
        var shape = new Shape();
        shape.Metadata.Type = "AIChatSessionChat";
        shape.Metadata.ChildContent = new HtmlString("<div>cached chat</div>");

        await events.DisplayingAsync(new ShapeDisplayContext { Shape = shape, ChildContent = shape.Metadata.ChildContent });

        Assert.Equal("img-src 'self' data: blob:; media-src 'self' data: blob:", httpContext.Response.Headers.ContentSecurityPolicy.ToString());
    }

    [Fact]
    public async Task ShapeEvents_AChatWidgetContentItem_SendsThePolicy_ButNotItsSummary()
    {
        var detailContext = new DefaultHttpContext();
        var detail = new Shape();
        detail.Metadata.Type = "Widget";
        detail.Metadata.DisplayType = "Detail";
        detail.Properties["ContentItem"] = new ContentItem { ContentType = "AIChat" };

        await CreateShapeEvents(detailContext, enabled: true).DisplayingAsync(new ShapeDisplayContext { Shape = detail });

        var summaryContext = new DefaultHttpContext();
        var summary = new Shape();
        summary.Metadata.Type = "Content";
        summary.Metadata.DisplayType = "SummaryAdmin";
        summary.Properties["ContentItem"] = new ContentItem { ContentType = "AIChat" };

        await CreateShapeEvents(summaryContext, enabled: true).DisplayingAsync(new ShapeDisplayContext { Shape = summary });

        Assert.True(detailContext.Response.Headers.ContainsKey("Content-Security-Policy"));
        Assert.False(summaryContext.Response.Headers.ContainsKey("Content-Security-Policy"));
    }

    [Fact]
    public async Task ShapeEvents_OtherShapes_OrThePolicyOff_SendNothing()
    {
        var otherShapeContext = new DefaultHttpContext();
        var other = new Shape();
        other.Metadata.Type = "Layout";

        await CreateShapeEvents(otherShapeContext, enabled: true).DisplayingAsync(new ShapeDisplayContext { Shape = other });

        var offContext = new DefaultHttpContext();
        var chat = new Shape();
        chat.Metadata.Type = "AIChatSessionChat";

        await CreateShapeEvents(offContext, enabled: false).DisplayingAsync(new ShapeDisplayContext { Shape = chat });

        Assert.False(otherShapeContext.Response.Headers.ContainsKey("Content-Security-Policy"));
        Assert.False(offContext.Response.Headers.ContainsKey("Content-Security-Policy"));
    }

    [Fact]
    public void ChatModules_NameEveryShapeThatRendersChat()
    {
        var services = new ServiceCollection();

        new AIChatStartup().ConfigureServices(services);
        new ChatInteractionsStartup().ConfigureServices(services);

        using var provider = services.BuildServiceProvider();
        var shapes = provider.GetRequiredService<IOptions<ChatImageContentSecurityPolicyShapeOptions>>().Value;

        Assert.Superset(new HashSet<string>(["AIChatSessionChat", "AIChatAdminWidget", "ChatInteractionChat"]), new HashSet<string>(shapes.ShapeTypes));
        Assert.Contains("AIChat", shapes.ContentTypes);
    }

    [Fact]
    public void ChatConfiguration_TellsTheChatWhichHostsImagesMayComeFrom()
    {
        var options = new ChatImageContentSecurityPolicyOptions { MediaCdnBaseUrl = "https://media.example.net/" };
        options.ImageSources.Add("https://tile.openstreetmap.org");
        var services = new ServiceCollection().AddOptions();
        services.AddSingleton(Mock.Of<IAntiforgery>());
        services.AddSingleton<IHttpContextAccessor>(new HttpContextAccessor());
        services.AddSingleton(CreatePolicy(options));
        services.AddSingleton(new ChatQueueTexts(new PassThroughLocalizer<ChatQueueTexts>()));
        services.AddSingleton<IStringLocalizer<AIChatUIConfiguration>>(new PassThroughLocalizer<AIChatUIConfiguration>());

        using var provider = services.BuildServiceProvider();
        var configuration = ActivatorUtilities.CreateInstance<AIChatUIConfiguration>(provider);

        var chat = JsonNode.Parse(configuration.SerializeChatConfig(new { appElementSelector = "#chat" }));
        var widget = JsonNode.Parse(configuration.SerializeWidgetConfig(new { chatConfig = new { appElementSelector = "#chat" } }));

        Assert.Equal(["tile.openstreetmap.org", "media.example.net"], chat["allowedImageHosts"]!.AsArray().Select(host => host!.GetValue<string>()));
        Assert.Equal(["tile.openstreetmap.org", "media.example.net"], widget["chatConfig"]!["allowedImageHosts"]!.AsArray().Select(host => host!.GetValue<string>()));
    }

    private static ChatImageContentSecurityPolicy CreatePolicy(ChatImageContentSecurityPolicyOptions options)
        => new(Options.Create(options), NullLogger<ChatImageContentSecurityPolicy>.Instance);

    private static ChatImageContentSecurityPolicyShapeEvents CreateShapeEvents(HttpContext httpContext, bool enabled)
    {
        var shapes = new ChatImageContentSecurityPolicyShapeOptions();
        shapes.ShapeTypes.Add("AIChatSessionChat");
        shapes.ContentTypes.Add("AIChat");

        return new ChatImageContentSecurityPolicyShapeEvents(
            CreatePolicy(new ChatImageContentSecurityPolicyOptions { Enabled = enabled }),
            Options.Create(shapes),
            new HttpContextAccessor { HttpContext = httpContext });
    }

    private sealed class StartedResponseFeature : HttpResponseFeature
    {
        public override bool HasStarted => true;
    }

    private sealed class PassThroughLocalizer<T> : IStringLocalizer<T>
    {
        public LocalizedString this[string name]
            => new(name, name);

        public LocalizedString this[string name, params object[] arguments]
            => new(name, string.Format(CultureInfo.InvariantCulture, name, arguments));

        public IEnumerable<LocalizedString> GetAllStrings(bool includeParentCultures)
            => [];
    }
}
