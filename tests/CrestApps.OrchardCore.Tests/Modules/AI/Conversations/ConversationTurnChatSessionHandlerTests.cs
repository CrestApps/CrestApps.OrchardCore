using CrestApps.Core;
using CrestApps.Core.AI.Chat;
using CrestApps.Core.AI.Models;
using CrestApps.OrchardCore.AI.Core.Conversations;
using CrestApps.OrchardCore.AI.Handlers;
using Microsoft.Extensions.AI;

namespace CrestApps.OrchardCore.Tests.Modules.AI.Conversations;

/// <summary>
/// One complete answer can follow several messages: a message can join an answer while the AI works on it, and an
/// answer can be stopped. The turn handlers must hear about each message once.
/// </summary>
public sealed class ConversationTurnChatSessionHandlerTests
{
    private static readonly DateTime _start = new(2026, 12, 24, 9, 0, 0, DateTimeKind.Utc);

    [Fact]
    public async Task AMessageAndItsAnswer_AreReportedOnce()
    {
        var notifier = new RecordingNotifier();
        var handler = new ConversationTurnChatSessionHandler(notifier);
        var session = NewSession();
        var prompts = new List<AIChatSessionPrompt>
        {
            Prompt(1, ChatRole.User, "Do you have dog beds?"),
            Prompt(2, ChatRole.Assistant, "Yes, three sizes."),
        };

        await handler.MessageCompletedAsync(Context(session, prompts), TestContext.Current.CancellationToken);

        prompts.Add(Prompt(3, ChatRole.User, "How much is the large one?"));
        prompts.Add(Prompt(4, ChatRole.Assistant, "It is 49 dollars."));

        await handler.MessageCompletedAsync(Context(session, prompts), TestContext.Current.CancellationToken);

        Assert.Equal(
            [
                ("Customer", "Do you have dog beds?"),
                ("Assistant", "Yes, three sizes."),
                ("Customer", "How much is the large one?"),
                ("Assistant", "It is 49 dollars."),
            ],
            notifier.Turns);
    }

    [Fact]
    public async Task AMessageThatJoinedTheFirstAnswer_IsReportedWithTheOneBeforeIt()
    {
        var notifier = new RecordingNotifier();
        var handler = new ConversationTurnChatSessionHandler(notifier);
        var session = NewSession();

        // The answer was working with its tools when the second message joined it. The part before it wrote something.
        var prompts = new List<AIChatSessionPrompt>
        {
            Prompt(1, ChatRole.User, "I am Jo, jo@example.com. Find the way."),
            Prompt(2, ChatRole.Assistant, "Let me look at the map."),
            Prompt(3, ChatRole.User, "Go left."),
            Prompt(4, ChatRole.Assistant, "Going left, it is two streets."),
        };

        await handler.MessageCompletedAsync(Context(session, prompts), TestContext.Current.CancellationToken);

        Assert.Equal(
            [
                ("Customer", "I am Jo, jo@example.com. Find the way."),
                ("Assistant", "Let me look at the map."),
                ("Customer", "Go left."),
                ("Assistant", "Going left, it is two streets."),
            ],
            notifier.Turns);
    }

    [Fact]
    public async Task APartThatOnlyCalledTools_IsNotReported()
    {
        var notifier = new RecordingNotifier();
        var handler = new ConversationTurnChatSessionHandler(notifier);
        var session = NewSession();
        var prompts = new List<AIChatSessionPrompt>
        {
            Prompt(1, ChatRole.User, "Find the way."),
            Prompt(2, ChatRole.Assistant, null),
            Prompt(3, ChatRole.User, "Go left."),
            Prompt(4, ChatRole.Assistant, "Going left."),
        };

        await handler.MessageCompletedAsync(Context(session, prompts), TestContext.Current.CancellationToken);

        Assert.Equal(
            [("Customer", "Find the way."), ("Customer", "Go left."), ("Assistant", "Going left.")],
            notifier.Turns);
    }

    [Fact]
    public async Task TheMessagesOfAStoppedAnswer_AreReportedWithTheNextCompleteAnswer()
    {
        var notifier = new RecordingNotifier();
        var handler = new ConversationTurnChatSessionHandler(notifier);
        var session = NewSession();
        var prompts = new List<AIChatSessionPrompt>
        {
            Prompt(1, ChatRole.User, "Hello."),
            Prompt(2, ChatRole.Assistant, "Hello, how can I help?"),
        };

        await handler.MessageCompletedAsync(Context(session, prompts), TestContext.Current.CancellationToken);
        notifier.Turns.Clear();

        // A stopped answer runs no session handler.
        prompts.Add(Prompt(3, ChatRole.User, "Tell me a long story."));
        prompts.Add(Prompt(4, ChatRole.Assistant, "Once upon a", isStopped: true));
        prompts.Add(Prompt(5, ChatRole.User, "Make it a short one."));
        prompts.Add(Prompt(6, ChatRole.Assistant, "A dog found a bone."));

        await handler.MessageCompletedAsync(Context(session, prompts), TestContext.Current.CancellationToken);

        Assert.Equal(
            [
                ("Customer", "Tell me a long story."),
                ("Assistant", "Once upon a"),
                ("Customer", "Make it a short one."),
                ("Assistant", "A dog found a bone."),
            ],
            notifier.Turns);
    }

    [Fact]
    public async Task ASessionThatIsOlderThanTheMarker_ReportsOnlyItsLastTurn_AndGoesOnFromThere()
    {
        var notifier = new RecordingNotifier();
        var handler = new ConversationTurnChatSessionHandler(notifier);

        // Its earlier turns were reported before the session kept track of them.
        var session = new AIChatSession { SessionId = "old" };
        var prompts = new List<AIChatSessionPrompt>
        {
            Prompt(1, ChatRole.User, "Hello."),
            Prompt(2, ChatRole.Assistant, "Hello, how can I help?"),
            Prompt(3, ChatRole.User, "Where is my order?"),
            Prompt(4, ChatRole.Assistant, "It left today."),
        };

        await handler.MessageCompletedAsync(Context(session, prompts), TestContext.Current.CancellationToken);

        Assert.Equal([("Customer", "Where is my order?"), ("Assistant", "It left today.")], notifier.Turns);

        notifier.Turns.Clear();
        prompts.Add(Prompt(5, ChatRole.User, "Thanks."));
        prompts.Add(Prompt(6, ChatRole.User, "And the invoice?"));
        prompts.Add(Prompt(7, ChatRole.Assistant, "I sent it by email."));

        await handler.MessageCompletedAsync(Context(session, prompts), TestContext.Current.CancellationToken);

        Assert.Equal(
            [("Customer", "Thanks."), ("Customer", "And the invoice?"), ("Assistant", "I sent it by email.")],
            notifier.Turns);
    }

    [Fact]
    public async Task AfterTheHistoryWasCleared_OnlyTheLastTurnIsReported()
    {
        var notifier = new RecordingNotifier();
        var handler = new ConversationTurnChatSessionHandler(notifier);
        var session = NewSession();

        await handler.MessageCompletedAsync(
            Context(session, [Prompt(1, ChatRole.User, "Hello."), Prompt(2, ChatRole.Assistant, "Hello!")]),
            TestContext.Current.CancellationToken);
        notifier.Turns.Clear();

        // The message the session remembers is gone.
        await handler.MessageCompletedAsync(
            Context(session, [Prompt(3, ChatRole.User, "A new start."), Prompt(4, ChatRole.Assistant, "Welcome back.")]),
            TestContext.Current.CancellationToken);

        Assert.Equal([("Customer", "A new start."), ("Assistant", "Welcome back.")], notifier.Turns);
    }

    [Fact]
    public async Task TheInitialPromptOfTheProfile_IsNotReported()
    {
        var notifier = new RecordingNotifier();
        var handler = new ConversationTurnChatSessionHandler(notifier);

        // The hub saves the profile's initial prompt as the first message of a new session.
        await handler.MessageCompletedAsync(
            Context(NewSession(), [Prompt(1, ChatRole.Assistant, "Welcome to the store."), Prompt(2, ChatRole.User, "Hello."), Prompt(3, ChatRole.Assistant, "Hello!")]),
            TestContext.Current.CancellationToken);

        Assert.Equal([("Customer", "Hello."), ("Assistant", "Hello!")], notifier.Turns);
    }

    [Fact]
    public async Task ASessionThatWentOnElsewhere_ReportsOnlyWhatFollowsTheLastReportedMessage()
    {
        var notifier = new RecordingNotifier();
        var handler = new ConversationTurnChatSessionHandler(notifier);

        // The completion API saved these two and moved the marker to the last one, without reporting them.
        var session = new AIChatSession { SessionId = "session" };
        session.Put(new ReportedConversationTurns { LastPromptId = "prompt2" });

        await handler.MessageCompletedAsync(
            Context(session, [Prompt(1, ChatRole.User, "Through the API."), Prompt(2, ChatRole.Assistant, "Answered there."), Prompt(3, ChatRole.User, "Now in the chat."), Prompt(4, ChatRole.Assistant, "Answered here.")]),
            TestContext.Current.CancellationToken);

        Assert.Equal([("Customer", "Now in the chat."), ("Assistant", "Answered here.")], notifier.Turns);
    }

    [Fact]
    public async Task AGeneratedPrompt_IsNotReported()
    {
        var notifier = new RecordingNotifier();
        var handler = new ConversationTurnChatSessionHandler(notifier);
        var generated = Prompt(1, ChatRole.Assistant, "Welcome to the store.");
        generated.IsGeneratedPrompt = true;

        await handler.MessageCompletedAsync(
            Context(NewSession(), [generated, Prompt(2, ChatRole.User, "Hello."), Prompt(3, ChatRole.Assistant, "Hello!")]),
            TestContext.Current.CancellationToken);

        Assert.Equal([("Customer", "Hello."), ("Assistant", "Hello!")], notifier.Turns);
    }

    // A session as the session manager starts it: none of its messages was reported yet.
    private static AIChatSession NewSession()
    {
        var session = new AIChatSession { SessionId = "session" };
        session.Put(new ReportedConversationTurns());

        return session;
    }

    private static AIChatSessionPrompt Prompt(int number, ChatRole role, string content, bool isStopped = false)
        => new()
        {
            ItemId = "prompt" + number,
            SessionId = "session",
            Role = role,
            Content = content,
            IsStopped = isStopped,
            CreatedUtc = _start.AddSeconds(number),
        };

    private static ChatMessageCompletedContext Context(AIChatSession session, List<AIChatSessionPrompt> prompts)
        => new()
        {
            Profile = new AIProfile { ItemId = "profile" },
            ChatSession = session,
            Prompts = prompts.ToList(),
        };

    private sealed class RecordingNotifier : IAIConversationTurnNotifier
    {
        public List<(string Role, string Text)> Turns { get; } = [];

        public Task NotifyAsync(AIChatSession session, string role, string text, CancellationToken cancellationToken = default)
        {
            Turns.Add((role, text));

            return Task.CompletedTask;
        }
    }
}
