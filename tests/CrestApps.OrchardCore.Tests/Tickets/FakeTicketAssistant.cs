using CrestApps.Core.AI;
using CrestApps.Core.AI.Completions;
using CrestApps.Core.AI.Deployments;
using CrestApps.Core.AI.Models;
using CrestApps.Core.AI.Profiles;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.AI.Suggestions.Services;
using CrestApps.OrchardCore.Tests.AISuggestions.Evaluation;
using CrestApps.OrchardCore.Tickets.AI;
using CrestApps.OrchardCore.Tickets.Models;
using CrestApps.OrchardCore.Tickets.Services;
using CrestApps.OrchardCore.Timeline.Services;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using OrchardCore.ContentManagement.Metadata;

namespace CrestApps.OrchardCore.Tests.Tickets;

/// <summary>
/// The production <see cref="TicketAssistant"/> over a fake AI provider: every message that would leave the site is
/// collected, so a test can say that none did.
/// </summary>
internal static class FakeTicketAssistant
{
    /// <summary>The AI profile the desks of a test name.</summary>
    public const string ProfileId = "profile-1";

    /// <summary>
    /// Builds the assistant.
    /// </summary>
    /// <param name="desks">The site's desks.</param>
    /// <param name="priorities">The site's priorities.</param>
    /// <param name="timeline">The timeline.</param>
    /// <param name="tickets">The ticket service.</param>
    /// <param name="answer">The provider: what it is sent in, the answer out.</param>
    /// <param name="sent">Collects everything sent to the provider.</param>
    public static TicketAssistant Create(ICatalog<TicketDesk> desks, ICatalog<TicketPriority> priorities, ITimelineService timeline, ITicketService tickets, Func<AIModelPrompt, string> answer, List<AIModelPrompt> sent)
    {
        var profile = new AIProfile { ItemId = ProfileId, Name = "Help desk", Type = AIProfileType.Chat };
        var profiles = new Mock<IAIProfileManager>();
        profiles.Setup(value => value.FindByIdAsync(ProfileId, It.IsAny<CancellationToken>())).ReturnsAsync(profile);

        var context = new AICompletionContext();
        var contexts = new Mock<IAICompletionContextBuilder>();
        contexts.Setup(value => value.BuildAsync(profile, It.IsAny<Action<AICompletionContext>>(), It.IsAny<CancellationToken>()))
            .Callback((object _, Action<AICompletionContext> configure, CancellationToken _) =>
            {
                context.SystemMessage = "You work for the help desk.";
                configure?.Invoke(context);
            })
            .ReturnsAsync(context);

        var deployment = new AIDeployment { Name = AIEvaluationKit.FakeModelName };
        var deployments = new Mock<IAIDeploymentManager>();
        deployments.Setup(value => value.ResolveSlotAsync(AIDeploymentSlotNames.Chat, It.IsAny<string>(), It.IsAny<string>(), It.IsAny<IReadOnlyDictionary<string, string>>(), It.IsAny<CancellationToken>())).ReturnsAsync(deployment);

        var completions = new Mock<IAICompletionService>();
        completions.Setup(value => value.CompleteAsync(deployment, It.IsAny<IEnumerable<ChatMessage>>(), context, It.IsAny<CancellationToken>()))
            .ReturnsAsync((AIDeployment _, IEnumerable<ChatMessage> messages, AICompletionContext _, CancellationToken _) =>
            {
                var prompt = new AIModelPrompt { SystemPrompt = context.SystemMessage, Input = string.Join("\n", messages.Select(message => message.Text)) };
                sent.Add(prompt);

                return new ChatResponse(new ChatMessage(ChatRole.Assistant, answer(prompt)));
            });

        var services = new ServiceCollection()
            .AddSingleton(tickets)
            .AddSingleton(profiles.Object)
            .AddSingleton(contexts.Object)
            .AddSingleton(deployments.Object)
            .AddSingleton(completions.Object)
            .BuildServiceProvider();

        return new TicketAssistant(desks, priorities, Mock.Of<IContentDefinitionManager>(), timeline, services, NullLogger<TicketAssistant>.Instance, new EvaluationLocalizer<TicketAssistant>());
    }
}
