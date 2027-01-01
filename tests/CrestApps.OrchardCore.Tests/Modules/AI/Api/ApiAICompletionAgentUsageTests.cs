using System.Reflection;
using System.Security.Claims;
using CrestApps.Core.AI;
using CrestApps.Core.AI.Chat;
using CrestApps.Core.AI.Completions;
using CrestApps.Core.AI.Deployments;
using CrestApps.Core.AI.Models;
using CrestApps.Core.Services;
using CrestApps.Core.Templates.Services;
using CrestApps.OrchardCore.AI.Core;
using CrestApps.OrchardCore.AI.Core.ApiKeys;
using CrestApps.OrchardCore.AI.Core.Services;
using CrestApps.OrchardCore.AI.Endpoints.Api;
using CrestApps.OrchardCore.AI.Endpoints.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;

namespace CrestApps.OrchardCore.Tests.Modules.AI.Api;

/// <summary>
/// The requests of the completion API that carry no chat session count as the usage of the AI profile that ran: the
/// endpoint is called, and the agent is read where the model is asked.
/// </summary>
public sealed class ApiAICompletionAgentUsageTests
{
    private static readonly AIProfile[] _profiles =
    [
        new() { ItemId = "chat", Name = "support", Type = AIProfileType.Chat, TitleType = AISessionTitleType.Generated },
        new() { ItemId = "template", Name = "follow-up", Type = AIProfileType.TemplatePrompt, PromptTemplate = "Write." },
        new() { ItemId = "utility", Name = "triage", Type = AIProfileType.Utility },
    ];

    [Fact]
    public async Task ATemplatePrompt_IsItsOwnUsage_AndTheTitleOfTheNewSessionIsTheChats()
        => Assert.Equal(["chat", "template"], await AskedAsAsync(new AICompletionRequest { ProfileId = "template", SessionProfileId = "chat" }));

    [Fact]
    public async Task AUtilityProfile_IsItsOwnUsage()
        => Assert.Equal(["utility"], await AskedAsAsync(new AICompletionRequest { ProfileId = "utility", Prompt = "Which desk?" }));

    private static async Task<List<string>> AskedAsAsync(AICompletionRequest request)
    {
        // Arrange
        var askedAs = new List<string>();
        var completionService = new Mock<IAICompletionService>();
        completionService
            .Setup(service => service.CompleteAsync(It.IsAny<AIDeployment>(), It.IsAny<IEnumerable<ChatMessage>>(), It.IsAny<AICompletionContext>(), It.IsAny<CancellationToken>()))
            .Callback(() => askedAs.Add(AIAgentUsageScope.Current?.ProfileId))
            .ReturnsAsync(() => new ChatResponse(new ChatMessage(ChatRole.Assistant, "An answer")));

        var profiles = new Mock<INamedCatalogManager<AIProfile>>();
        profiles
            .Setup(manager => manager.FindByIdAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((string id, CancellationToken _) => _profiles.Single(profile => profile.ItemId == id));

        var authorization = new Mock<IAuthorizationService>();
        authorization
            .Setup(service => service.AuthorizeAsync(It.IsAny<ClaimsPrincipal>(), It.IsAny<object>(), It.IsAny<IEnumerable<IAuthorizationRequirement>>()))
            .ReturnsAsync(AuthorizationResult.Success());

        var sessions = new Mock<IAIChatSessionManager>();
        sessions
            .Setup(manager => manager.NewAsync(It.IsAny<AIProfile>(), It.IsAny<NewAIChatSessionContext>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((AIProfile profile, NewAIChatSessionContext _, CancellationToken _) => new AIChatSession { SessionId = "session-1", ProfileId = profile.ItemId });

        var contextBuilder = new Mock<IAICompletionContextBuilder>();
        contextBuilder
            .Setup(builder => builder.BuildAsync(It.IsAny<object>(), It.IsAny<Action<AICompletionContext>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => new AICompletionContext());

        var deployments = new Mock<IAIDeploymentManager>();
        deployments
            .Setup(manager => manager.ResolveSlotAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<IReadOnlyDictionary<string, string>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new AIDeployment { Name = "chat-main" });

        var renderer = new Mock<IAIProfileTextRenderer>();
        renderer
            .Setup(service => service.RenderAsync(It.IsAny<string>(), It.IsAny<IReadOnlyDictionary<string, object>>()))
            .ReturnsAsync("Write a follow-up.");

        var accessor = new HttpContextAccessor
        {
            HttpContext = new DefaultHttpContext
            {
                User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, "user-1")], AIApiKeys.Scheme)),
            },
        };

        object[] services =
        [
            authorization.Object, profiles.Object, sessions.Object, Mock.Of<IAIChatSessionPromptStore>(), renderer.Object, accessor,
            completionService.Object, contextBuilder.Object, Mock.Of<ITemplateService>(), deployments.Object,
            NullLogger<ApiAICompletionAgentUsageTests>.Instance, request,
        ];

        var method = typeof(ApiAICompletionEndpoint)
            .GetMethod("HandleAsync", BindingFlags.NonPublic | BindingFlags.Static)
            .MakeGenericMethod(typeof(ApiAICompletionAgentUsageTests));
        var arguments = method.GetParameters().Select(parameter => services.FirstOrDefault(parameter.ParameterType.IsInstanceOfType)).ToArray();

        // Act
        await (Task<IResult>)method.Invoke(null, arguments);

        return askedAs;
    }
}
