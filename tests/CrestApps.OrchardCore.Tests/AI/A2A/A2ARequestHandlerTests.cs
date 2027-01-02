using System.Runtime.CompilerServices;
using System.Security.Claims;
using A2A;
using CrestApps.Core;
using CrestApps.Core.AI.A2A.Models;
using CrestApps.Core.AI.A2A.Services;
using CrestApps.Core.AI.Completions;
using CrestApps.Core.AI.Deployments;
using CrestApps.Core.AI.Models;
using CrestApps.Core.AI.Profiles;
using CrestApps.Core.AI.Tooling;
using CrestApps.Core.Security;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.AI.A2A.Models;
using CrestApps.OrchardCore.AI.A2A.Services;
using CrestApps.OrchardCore.AI.Core;
using CrestApps.OrchardCore.AI.Core.Services;
using CrestApps.OrchardCore.Tests.Agent;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Moq;
using OrchardCore.Entities;
using OrchardCore.Modules;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.Tests.AI.A2A;

/// <summary>
/// The Orchard Core A2A host keeps no tasks: a message naming a task is answered as if no task had the id. A streamed
/// run follows the agent's own rule like a plain one, and ends with its client.
/// </summary>
public sealed class A2ARequestHandlerTests
{
    private static readonly AIProfile _staff = CreateAgent("staff", AIToolCallers.SignedInUsers);

    [Fact]
    public async Task AMessageNamingATask_IsAnsweredAsIfNoTaskHadTheId()
    {
        // Arrange
        var handler = CreateHandler(new HttpContextAccessor());
        var request = Request("hello", taskId: "someone-elses-task");

        // Act
        var sent = await Assert.ThrowsAsync<A2AException>(() => handler.SendMessageAsync(request, null, TestContext.Current.CancellationToken));
        var streamed = await Assert.ThrowsAsync<A2AException>(async () =>
        {
            await foreach (var _ in handler.SendStreamingMessageAsync(request, null, TestContext.Current.CancellationToken))
            {
            }
        });

        // Assert
        Assert.Equal(A2AErrorCode.TaskNotFound, sent.ErrorCode);
        Assert.Equal(A2AErrorCode.TaskNotFound, streamed.ErrorCode);
    }

    [Fact]
    public async Task AStreamedMessage_FromAVisitor_ForAnAgentForSignedInUsers_FailsAsNotFound_AndNeverRuns()
    {
        // Arrange
        var completion = new BlockingCompletionService();
        var accessor = new HttpContextAccessor();
        using var services = CreateServices(accessor, completion);
        accessor.HttpContext = Context(services, new ClaimsPrincipal(new ClaimsIdentity()), "staff");
        var handler = CreateHandler(accessor);

        // Act
        var updates = new List<StreamResponse>();

        await foreach (var update in handler.SendStreamingMessageAsync(Request("hello"), null, TestContext.Current.CancellationToken))
        {
            updates.Add(update);
        }

        // Assert
        var status = Assert.Single(updates).StatusUpdate;
        Assert.Equal(TaskState.Failed, status.Status.State);
        Assert.Equal(A2AExposedAgents.NotFoundMessage, status.Status.Message.Parts.Single().Text);
        Assert.Equal(0, completion.Started);
    }

    [Fact]
    public async Task AStreamedRun_WhoseClientStopsReading_IsCancelledAndAwaited()
    {
        // Arrange
        var completion = new BlockingCompletionService();
        var accessor = new HttpContextAccessor();
        using var services = CreateServices(accessor, completion);
        accessor.HttpContext = Context(services, SignedInUser(), "staff");
        var handler = CreateHandler(accessor);

        // Act: the client reads the working status and the first chunk, then leaves.
        var stream = handler.SendStreamingMessageAsync(Request("hello"), null, TestContext.Current.CancellationToken);

        await using (var enumerator = stream.GetAsyncEnumerator(TestContext.Current.CancellationToken))
        {
            Assert.True(await enumerator.MoveNextAsync());
            Assert.Equal(TaskState.Working, enumerator.Current.StatusUpdate.Status.State);
            Assert.True(await enumerator.MoveNextAsync());
            Assert.Equal("first", enumerator.Current.ArtifactUpdate.Artifact.Parts.Single().Text);
        }

        // Assert: the run saw the cancellation and ended before the stream was done.
        Assert.Equal(1, completion.Started);
        Assert.True(completion.Cancelled);
        Assert.True(completion.Ended);
    }

    [Fact]
    public async Task AStreamedRun_ThatFailsOnItsOwn_EndsWithAFailedStatus()
    {
        // Arrange
        var accessor = new HttpContextAccessor();
        using var services = CreateServices(accessor, new FailingCompletionService());
        accessor.HttpContext = Context(services, SignedInUser(), "staff");
        var handler = CreateHandler(accessor);

        // Act
        var updates = new List<StreamResponse>();

        await foreach (var update in handler.SendStreamingMessageAsync(Request("hello"), null, TestContext.Current.CancellationToken))
        {
            updates.Add(update);
        }

        // Assert: the client hears that the run failed, as the non-streaming path answers it.
        var status = updates[^1].StatusUpdate;
        Assert.Equal(TaskState.Failed, status.Status.State);
        Assert.Equal("An error occurred while executing agent 'staff'.", status.Status.Message.Parts.Single().Text);
    }

    [Fact]
    public async Task WhatAnAgentUses_IsTheAgentsUsage_StreamedOrNot()
    {
        // Arrange
        var completion = new AnsweringCompletionService();
        var accessor = new HttpContextAccessor();
        using var services = CreateServices(accessor, completion);
        accessor.HttpContext = Context(services, SignedInUser(), "staff");
        var handler = CreateHandler(accessor);

        // Act
        await handler.SendMessageAsync(Request("hello"), null, TestContext.Current.CancellationToken);

        await foreach (var _ in handler.SendStreamingMessageAsync(Request("hello"), null, TestContext.Current.CancellationToken))
        {
        }

        // Assert
        Assert.Equal(["staff", "staff"], completion.AskedAs);
    }

    private static OrchardCoreA2ARequestHandler CreateHandler(IHttpContextAccessor accessor)
        => new(accessor, Mock.Of<IClock>(clock => clock.UtcNow == new DateTime(2026, 12, 19, 0, 0, 0, DateTimeKind.Utc)));

    private static SendMessageRequest Request(string text, string taskId = null)
        => new()
        {
            Message = new Message
            {
                Role = Role.User,
                MessageId = Guid.NewGuid().ToString(),
                TaskId = taskId,
                Parts = [Part.FromText(text)],
            },
        };

    private static DefaultHttpContext Context(IServiceProvider services, ClaimsPrincipal user, string agentName)
    {
        var context = new DefaultHttpContext
        {
            RequestServices = services,
            User = user,
        };

        context.Request.QueryString = new QueryString("?agent=" + agentName);

        return context;
    }

    private static ServiceProvider CreateServices(IHttpContextAccessor accessor, IAICompletionService completion)
    {
        var site = new SiteSettings();
        site.Put(new A2AHostSettings { ExposeAllAgents = true });
        var siteService = new Mock<ISiteService>();
        siteService.Setup(service => service.GetSiteSettingsAsync()).ReturnsAsync(site);

        var profiles = new Mock<IAIProfileManager>();
        profiles.Setup(manager => manager.GetAsync(AIProfileType.Agent, It.IsAny<CancellationToken>())).ReturnsAsync([_staff]);

        var contextBuilder = new Mock<IAICompletionContextBuilder>();
        contextBuilder
            .Setup(builder => builder.BuildAsync(It.IsAny<object>(), It.IsAny<Action<AICompletionContext>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => new AICompletionContext());

        var deployments = new Mock<IAIDeploymentManager>();
        deployments
            .Setup(manager => manager.ResolveSlotAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<IReadOnlyDictionary<string, string>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new AIDeployment { Name = "chat" });

        return new ServiceCollection()
            .AddLogging()
            .AddSingleton(siteService.Object)
            .AddSingleton(profiles.Object)
            .AddSingleton(accessor)
            .AddSingleton<IUserAccessor>(provider => new UserAccessor(provider.GetRequiredService<IHttpContextAccessor>()))
            .AddSingleton<IAuthorizationService>(new FakeAuthorizationService((_, _) => true))
            .AddScoped<IAIToolAccessGate, OrchardCoreAIToolAccessGate>()
            .AddSingleton<IAIToolAuditSink>(new NullAuditSink())
            .AddSingleton<IOptions<A2AHostOptions>>(Options.Create(new A2AHostOptions()))
            .AddSingleton(contextBuilder.Object)
            .AddSingleton(deployments.Object)
            .AddSingleton(completion)
            .BuildServiceProvider();
    }

    private static AIProfile CreateAgent(string name, AIToolCallers callers)
    {
        var agent = new AIProfile { ItemId = name, Name = name, Type = AIProfileType.Agent };
        agent.Put(new AIAgentAccessMetadata { Callers = callers });

        return agent;
    }

    private static ClaimsPrincipal SignedInUser()
        => new(new ClaimsIdentity(
        [
            new Claim(ClaimTypes.NameIdentifier, AgentToolTestContext.UserId),
            new Claim(ClaimTypes.Name, AgentToolTestContext.UserName),
        ], "Identity.Application"));

    private sealed class NullAuditSink : IAIToolAuditSink
    {
        public Task RecordAsync(AIToolAuditRecord record, CancellationToken cancellationToken = default)
            => Task.CompletedTask;
    }

    /// <summary>
    /// Fails before it streams anything, as a provider error does.
    /// </summary>
    private sealed class FailingCompletionService : IAICompletionService
    {
        public Task<ChatResponse> CompleteAsync(AIDeployment deployment, IEnumerable<ChatMessage> messages, AICompletionContext context, CancellationToken cancellationToken = default)
            => throw new NotSupportedException();

        public async IAsyncEnumerable<ChatResponseUpdate> CompleteStreamingAsync(
            AIDeployment deployment,
            IEnumerable<ChatMessage> messages,
            AICompletionContext context,
            [EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            await Task.Yield();

            throw new InvalidOperationException("The provider failed.");
#pragma warning disable CS0162 // An iterator needs a yield.
            yield break;
#pragma warning restore CS0162
        }
    }

    /// <summary>
    /// Answers, and notes which agent each request was counted as.
    /// </summary>
    private sealed class AnsweringCompletionService : IAICompletionService
    {
        public List<string> AskedAs { get; } = [];

        public Task<ChatResponse> CompleteAsync(AIDeployment deployment, IEnumerable<ChatMessage> messages, AICompletionContext context, CancellationToken cancellationToken = default)
        {
            AskedAs.Add(AIAgentUsageScope.Current?.ProfileId);

            return Task.FromResult(new ChatResponse(new ChatMessage(ChatRole.Assistant, "An answer")));
        }

        // The usage of a streamed answer is recorded when its stream ends, so the agent is read after the last chunk.
        public async IAsyncEnumerable<ChatResponseUpdate> CompleteStreamingAsync(
            AIDeployment deployment,
            IEnumerable<ChatMessage> messages,
            AICompletionContext context,
            [EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            await Task.Yield();

            yield return new ChatResponseUpdate(ChatRole.Assistant, "An answer");

            AskedAs.Add(AIAgentUsageScope.Current?.ProfileId);
        }
    }

    /// <summary>
    /// Streams one chunk, then waits until it is cancelled.
    /// </summary>
    private sealed class BlockingCompletionService : IAICompletionService
    {
        public int Started { get; private set; }

        public bool Cancelled { get; private set; }

        public bool Ended { get; private set; }

        public Task<ChatResponse> CompleteAsync(AIDeployment deployment, IEnumerable<ChatMessage> messages, AICompletionContext context, CancellationToken cancellationToken = default)
            => throw new NotSupportedException();

        public async IAsyncEnumerable<ChatResponseUpdate> CompleteStreamingAsync(
            AIDeployment deployment,
            IEnumerable<ChatMessage> messages,
            AICompletionContext context,
            [EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            Started++;

            try
            {
                yield return new ChatResponseUpdate(ChatRole.Assistant, "first");

                try
                {
                    await Task.Delay(Timeout.Infinite, cancellationToken);
                }
                catch (OperationCanceledException)
                {
                    Cancelled = true;

                    throw;
                }
            }
            finally
            {
                Ended = true;
            }
        }
    }
}
