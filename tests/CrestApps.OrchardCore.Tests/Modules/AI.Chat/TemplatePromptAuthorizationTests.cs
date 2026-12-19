using System.Reflection;
using System.Security.Claims;
using System.Threading.Channels;
using CrestApps.Core.AI.Chat.Models;
using CrestApps.Core.AI.Models;
using CrestApps.Core.AI.Profiles;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.AI.Chat.Hubs;
using CrestApps.OrchardCore.AI.Endpoints.Api;
using CrestApps.OrchardCore.AI.Endpoints.Models;
using CrestApps.OrchardCore.Tests.Agent;
using CrestApps.OrchardCore.Tests.Agent.AIModels;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;

namespace CrestApps.OrchardCore.Tests.Modules.AI.Chat;

/// <summary>
/// A template prompt runs in another profile's chat: the caller must be allowed to use both profiles, on the chat API
/// and on the chat hub alike.
/// </summary>
public sealed class TemplatePromptAuthorizationTests
{
    private static readonly AIProfile _template = new() { ItemId = "template", Name = "summarize", Type = AIProfileType.TemplatePrompt, PromptTemplate = "Summarize." };
    private static readonly AIProfile _session = new() { ItemId = "session", Name = "support", Type = AIProfileType.Chat };

    [Theory]
    [InlineData("template")]
    [InlineData("session")]
    public async Task ChatApi_RefusesATemplatePromptWhenTheCallerMayNotUseEitherProfile(string allowedOnly)
    {
        // Arrange
        var profiles = new Mock<INamedCatalogManager<AIProfile>>();
        profiles.Setup(manager => manager.FindByIdAsync("template", It.IsAny<CancellationToken>())).ReturnsAsync(_template);
        profiles.Setup(manager => manager.FindByIdAsync("session", It.IsAny<CancellationToken>())).ReturnsAsync(_session);
        var authorization = new FakeAuthorizationService((permission, resource) => resource is AIProfile profile && profile.ItemId == allowedOnly);
        var httpContextAccessor = new HttpContextAccessor { HttpContext = new DefaultHttpContext { User = new ClaimsPrincipal(new ClaimsIdentity("Test")) } };

        var handle = typeof(ApiAICompletionEndpoint)
            .GetMethod("HandleAsync", BindingFlags.NonPublic | BindingFlags.Static)
            .MakeGenericMethod(typeof(TemplatePromptAuthorizationTests));
        var arguments = handle.GetParameters()
            .Select(parameter => parameter.ParameterType switch
            {
                var type when type == typeof(Microsoft.AspNetCore.Authorization.IAuthorizationService) => authorization,
                var type when type == typeof(INamedCatalogManager<AIProfile>) => profiles.Object,
                var type when type == typeof(IHttpContextAccessor) => httpContextAccessor,
                var type when type == typeof(AICompletionRequest) => new AICompletionRequest { ProfileId = "template", SessionProfileId = "session" },
                _ => (object)null,
            })
            .ToArray();

        // Act
        var result = await (Task<IResult>)handle.Invoke(null, arguments);

        // Assert
        Assert.IsType<ForbidHttpResult>(result);
    }

    [Theory]
    [InlineData("template")]
    [InlineData("session")]
    public async Task ChatHub_RefusesATemplatePromptWhenTheCallerMayNotUseEitherProfile(string allowedOnly)
    {
        // Arrange
        var profiles = new Mock<IAIProfileManager>();
        profiles.Setup(manager => manager.FindByIdAsync("template", It.IsAny<CancellationToken>())).ReturnsAsync(_template);
        profiles.Setup(manager => manager.FindByIdAsync("session", It.IsAny<CancellationToken>())).ReturnsAsync(_session);
        using var services = new ServiceCollection().AddSingleton(profiles.Object).BuildServiceProvider();

        var caller = new Mock<IAIChatHubClient>();
        var clients = new Mock<IHubCallerClients<IAIChatHubClient>>();
        clients.Setup(hubClients => hubClients.Caller).Returns(caller.Object);

        var hub = new TestHub(services, allowedOnly) { Clients = clients.Object };
        var channel = Channel.CreateUnbounded<CompletionPartialMessage>();

        // Act
        await hub.SendAsync(channel.Writer, services, TestContext.Current.CancellationToken);

        // Assert
        caller.Verify(client => client.ReceiveError(It.IsAny<string>()), Times.Once);
        Assert.Contains("template", hub.Checked);
    }

    private sealed class TestHub : AIChatHub
    {
        private readonly string _allowedOnly;

        public TestHub(IServiceProvider services, string allowedOnly)
            : base(services, TimeProvider.System, NullLogger<AIChatHub>.Instance, new PassThroughStringLocalizer<AIChatHub>())
        {
            _allowedOnly = allowedOnly;
        }

        public List<string> Checked { get; } = [];

        public Task SendAsync(ChannelWriter<CompletionPartialMessage> writer, IServiceProvider services, CancellationToken cancellationToken)
            => HandleSendMessageAsync(writer, services, "template", prompt: null, sessionId: null, sessionProfileId: "session", cancellationToken);

        protected override Task<bool> AuthorizeProfileAsync(IServiceProvider services, AIProfile profile)
        {
            Checked.Add(profile.ItemId);

            return Task.FromResult(profile.ItemId == _allowedOnly);
        }
    }
}
