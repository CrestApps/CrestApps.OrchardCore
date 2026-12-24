using System.Security.Claims;
using System.Text.Json;
using CrestApps.Core;
using CrestApps.Core.AI.Models;
using CrestApps.OrchardCore.ContactCenter.Core.Services;
using CrestApps.OrchardCore.ContactCenter.Endpoints;
using CrestApps.OrchardCore.Omnichannel.Core.Models;
using CrestApps.OrchardCore.Omnichannel.Voice.Models;
using CrestApps.OrchardCore.Tests.Agent;
using CrestApps.OrchardCore.Tests.Modules.ContactCenter.AITools;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.Extensions.AI;
using Moq;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Tests.Modules.ContactCenter;

/// <summary>
/// The supervisor dashboard reads the transcript of a call the AI holds right now. A call that just ended gives its last
/// words only, for a page that was following it, and no other conversation is shown.
/// </summary>
public sealed class SupervisorAICallTranscriptEndpointTests
{
    private readonly ContactCenterOperationsToolHarness _harness = new();

    public SupervisorAICallTranscriptEndpointTests()
    {
        List<AIChatSessionPrompt> prompts =
        [
            CreatePrompt(ChatRole.Assistant, "How can I help?", minutesAgo: 30),
            CreatePrompt(ChatRole.User, "My card number is on file.", minutesAgo: 29),
            CreatePrompt(ChatRole.Assistant, "Goodbye.", minutesAgo: 1),
        ];

        _harness.Prompts.Setup(store => store.GetPromptsAsync("session-call-1")).ReturnsAsync(prompts);
    }

    [Fact]
    public async Task HandleTranscriptAsync_ForALiveCall_ReturnsEveryTurn()
    {
        // Arrange
        _harness.AddLiveAICall("call-1", "campaign-1");

        // Act
        var transcript = ReadOk(await GetAsync("call-1"));

        // Assert
        Assert.True(transcript.GetProperty("Live").GetBoolean());
        Assert.Equal(3, transcript.GetProperty("Total").GetInt32());
        Assert.Equal(["How can I help?", "My card number is on file.", "Goodbye."], ReadTexts(transcript));
    }

    [Fact]
    public async Task HandleTranscriptAsync_ForALiveCall_SkipsTheTurnsThePageHas()
    {
        // Arrange
        _harness.AddLiveAICall("call-1", "campaign-1");

        // Act
        var transcript = ReadOk(await GetAsync("call-1", after: 2));

        // Assert
        Assert.Equal(["Goodbye."], ReadTexts(transcript));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task HandleTranscriptAsync_ForACallTheAIHasLeft_ReturnsItsLastWordsOnly(bool escalated)
    {
        // Arrange
        var activity = _harness.AddLiveAICall("call-1", "campaign-1");

        if (escalated)
        {
            activity.AiEscalated = true;
        }
        else
        {
            activity.Status = ActivityStatus.Completed;
        }

        // Act
        var transcript = ReadOk(await GetAsync("call-1"));

        // Assert: the page is told that the AI left, and nothing said long before that is returned.
        Assert.False(transcript.GetProperty("Live").GetBoolean());
        Assert.Equal(3, transcript.GetProperty("Total").GetInt32());
        Assert.Equal(["Goodbye."], ReadTexts(transcript));
    }

    [Fact]
    public async Task HandleTranscriptAsync_ForAConversationThatIsNotAnAICall_FindsNothing()
    {
        // Arrange
        var activity = _harness.AddLiveAICall("call-1", "campaign-1");

        activity.Channel = "SMS";
        activity.Remove<AILiveCall>();

        // Act
        var result = await GetAsync("call-1");

        // Assert
        Assert.IsType<NotFound>(result);
        _harness.Prompts.Verify(store => store.GetPromptsAsync(It.IsAny<string>()), Times.Never);
    }

    [Fact]
    public async Task HandleTranscriptAsync_ForACallerWhoMayNotMonitor_IsForbidden()
    {
        // Arrange
        _harness.AddLiveAICall("call-1", "campaign-1");

        // Act
        var result = await GetAsync("call-1", authorized: false);

        // Assert
        Assert.IsType<ForbidHttpResult>(result);
    }

    private Task<IResult> GetAsync(string activityId, int? after = null, bool authorized = true)
    {
        var clock = new Mock<IClock>();
        clock.Setup(value => value.UtcNow).Returns(ContactCenterOperationsToolHarness.Now);

        return SupervisorAICallsEndpoints.HandleTranscriptAsync(
            activityId,
            after,
            new FakeAuthorizationService((permission, _) => authorized && permission.Name == "MonitorContactCenter"),
            _harness.Activities.Object,
            _harness.Prompts.Object,
            Mock.Of<ISupervisorQueueAuthorizationService>(service => service.IsAuthorizedAsync(It.IsAny<ClaimsPrincipal>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()) == Task.FromResult(true)),
            clock.Object,
            new DefaultHttpContext
            {
                RequestAborted = TestContext.Current.CancellationToken,
            });
    }

    private static AIChatSessionPrompt CreatePrompt(ChatRole role, string content, int minutesAgo)
        => new()
        {
            Role = role,
            Content = content,
            CreatedUtc = ContactCenterOperationsToolHarness.Now.AddMinutes(-minutesAgo),
        };

    private static JsonElement ReadOk(IResult result)
        => JsonSerializer.SerializeToElement(Assert.IsAssignableFrom<IValueHttpResult>(result).Value);

    private static IEnumerable<string> ReadTexts(JsonElement transcript)
        => transcript.GetProperty("Turns").EnumerateArray().Select(turn => turn.GetProperty("Text").GetString());
}
