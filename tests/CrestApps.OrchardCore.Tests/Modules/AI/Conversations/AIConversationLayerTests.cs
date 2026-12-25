using System.Text.Json.Nodes;
using CrestApps.Core;
using CrestApps.Core.AI.Completions;
using CrestApps.Core.AI.Handlers;
using CrestApps.Core.AI.Models;
using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.AI.Core.Conversations;
using CrestApps.OrchardCore.AI.Core.Handlers;
using CrestApps.OrchardCore.AI.Core.Services;
using CrestApps.OrchardCore.Tests.Doubles;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using OrchardCore.ContentManagement;

namespace CrestApps.OrchardCore.Tests.Modules.AI.Conversations;

public sealed class AIConversationLayerTests
{
    [Fact]
    public async Task AttachAsync_OffersTheProfilesToolsAndTheChannelsSystemTools()
    {
        var registry = new Mock<IToolRegistry>();
        registry.Setup(x => x.GetAllAsync(It.IsAny<AICompletionContext>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([new ToolRegistryEntry { Id = "lookup", Name = "lookup", Source = ToolRegistryEntrySource.Local }]);

        var context = new AICompletionContext();

        var entries = await AIConversationTools.AttachAsync(
            registry.Object,
            context,
            [AIConversationTools.SystemTool(CrestApps.OrchardCore.Tests.Omnichannel.ChannelToolTestServices.CreateToolDefinitions().Value, "endCall", "Ends the call.")],
            TestContext.Current.CancellationToken);

        Assert.Equal(["lookup", "endCall"], entries.Select(entry => entry.Name));
        Assert.Same(entries, context.AdditionalProperties[FunctionInvocationAICompletionServiceHandler.ScopedEntriesKey]);
    }

    [Fact]
    public async Task AttachAsync_DoesNotOfferASystemToolTwice()
    {
        var registry = new Mock<IToolRegistry>();
        registry.Setup(x => x.GetAllAsync(It.IsAny<AICompletionContext>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([AIConversationTools.SystemTool(CrestApps.OrchardCore.Tests.Omnichannel.ChannelToolTestServices.CreateToolDefinitions().Value, "endCall", "Ends the call.")]);

        var entries = await AIConversationTools.AttachAsync(
            registry.Object,
            new AICompletionContext(),
            [AIConversationTools.SystemTool(CrestApps.OrchardCore.Tests.Omnichannel.ChannelToolTestServices.CreateToolDefinitions().Value, "endCall", "Ends the call.")],
            TestContext.Current.CancellationToken);

        Assert.Single(entries);
    }

    [Fact]
    public async Task AttachAsync_OffersOnlySystemTools_WhenTheProfileDisablesTools()
    {
        var registry = new Mock<IToolRegistry>(MockBehavior.Strict);

        var entries = await AIConversationTools.AttachAsync(
            registry.Object,
            new AICompletionContext { DisableTools = true },
            [AIConversationTools.SystemTool(CrestApps.OrchardCore.Tests.Omnichannel.ChannelToolTestServices.CreateToolDefinitions().Value, "endCall", "Ends the call.")],
            TestContext.Current.CancellationToken);

        Assert.Equal("endCall", Assert.Single(entries).Name);
    }

    [Fact]
    public async Task RecordRuns_ReportsWhatAToolWasAskedAndReturned_ButNotAFailedRun()
    {
        // Arrange
        var runs = new List<AIToolRun>();
        var booking = AIFunctionFactory.Create((string time) => new { booked = time }, "book");
        var failing = AIFunctionFactory.Create(string () => throw new InvalidOperationException("Offline."), "failing");
        var context = new AICompletionContext();
        context.AdditionalProperties[FunctionInvocationAICompletionServiceHandler.ScopedEntriesKey] = new List<ToolRegistryEntry>
        {
            new() { Id = "book", Name = "book", CreateAsync = _ => ValueTask.FromResult<AITool>(booking) },
            new() { Id = "failing", Name = "failing", CreateAsync = _ => ValueTask.FromResult<AITool>(failing) },
        };

        // Act
        AIConversationTools.RecordRuns(context, runs.Add);
        var entries = (IReadOnlyList<ToolRegistryEntry>)context.AdditionalProperties[FunctionInvocationAICompletionServiceHandler.ScopedEntriesKey];
        var tools = new List<AIFunction>();

        foreach (var entry in entries)
        {
            tools.Add((AIFunction)await entry.CreateAsync(null));
        }

        var result = await tools[0].InvokeAsync(new AIFunctionArguments { ["time"] = "3pm" }, TestContext.Current.CancellationToken);
        await Assert.ThrowsAsync<InvalidOperationException>(async () => await tools[1].InvokeAsync(new AIFunctionArguments(), TestContext.Current.CancellationToken));

        // Assert
        var run = Assert.Single(runs);
        Assert.Equal("book", run.Name);
        Assert.Equal("""{"time":"3pm"}""", run.Arguments);
        Assert.Equal("""{"booked":"3pm"}""", run.Result);
        Assert.NotNull(result);
    }

    /// <summary>
    /// A reply that is asked for again gets the results of the tools that already ran for it. Only a tool that changes
    /// nothing runs again, and only when it is asked something else: the first attempt may have looked up one order and
    /// the reply needs another.
    /// </summary>
    [Fact]
    public async Task Replay_ReturnsTheFirstResultForTheSameArguments_AndRunsOnlyAReadingToolForOtherArguments()
    {
        // Arrange
        var lookedUp = new List<string>();
        var booked = new List<string>();
        var lookup = AIFunctionFactory.Create((string order) =>
        {
            lookedUp.Add(order);

            return $"Order {order} has shipped.";
        }, "lookup");
        var book = AIFunctionFactory.Create((string time) =>
        {
            booked.Add(time);

            return $"Booked for {time}.";
        }, "book");
        var context = new AICompletionContext();
        context.AdditionalProperties[FunctionInvocationAICompletionServiceHandler.ScopedEntriesKey] = new List<ToolRegistryEntry>
        {
            new() { Id = "lookup", Name = "lookup", Kind = AIToolKind.Read, CreateAsync = _ => ValueTask.FromResult<AITool>(lookup) },
            new() { Id = "book", Name = "book", Kind = AIToolKind.Write, CreateAsync = _ => ValueTask.FromResult<AITool>(book) },
        };

        // Act: the first attempt looked up order A and booked 3pm.
        AIConversationTools.Replay(context,
        [
            new AIToolRun { Name = "lookup", Arguments = """{"order":"A"}""", Result = "Order A has shipped." },
            new AIToolRun { Name = "book", Arguments = """{"time":"3pm"}""", Result = "Booked for 3pm." },
        ]);
        var entries = (IReadOnlyList<ToolRegistryEntry>)context.AdditionalProperties[FunctionInvocationAICompletionServiceHandler.ScopedEntriesKey];
        var tools = new List<AIFunction>();

        foreach (var entry in entries)
        {
            tools.Add((AIFunction)await entry.CreateAsync(null));
        }

        var sameLookup = await tools[0].InvokeAsync(new AIFunctionArguments { ["order"] = "A" }, TestContext.Current.CancellationToken);
        var otherLookup = await tools[0].InvokeAsync(new AIFunctionArguments { ["order"] = "B" }, TestContext.Current.CancellationToken);
        var sameBooking = await tools[1].InvokeAsync(new AIFunctionArguments { ["time"] = "3pm" }, TestContext.Current.CancellationToken);
        var otherBooking = await tools[1].InvokeAsync(new AIFunctionArguments { ["time"] = "4pm" }, TestContext.Current.CancellationToken);

        // Assert: only order B was looked up, and nothing was booked again.
        Assert.Equal(["B"], lookedUp);
        Assert.Empty(booked);
        Assert.Contains("Order A has shipped.", sameLookup.ToString(), StringComparison.Ordinal);
        Assert.Contains("Order B has shipped.", otherLookup.ToString(), StringComparison.Ordinal);
        Assert.Contains("Booked for 3pm.", sameBooking.ToString(), StringComparison.Ordinal);
        Assert.Contains("Booked for 3pm.", otherBooking.ToString(), StringComparison.Ordinal);
    }

    /// <summary>
    /// CrestApps.Core reads the entry to decide whether a tool may run, for example whether a person must approve it, so a
    /// wrapped tool's entry that loses a property lets the tool run where it must not.
    /// </summary>
    [Fact]
    public void AWrappedTool_KeepsEveryPropertyOfItsEntry()
    {
        // Arrange
        var original = new ToolRegistryEntry
        {
            Id = "mcp:crm:book",
            Name = "book",
            Description = "Books a callback.",
            Source = ToolRegistryEntrySource.McpServer,
            SourceId = "crm",
            CreateAsync = _ => ValueTask.FromResult<AITool>(null),
            RequiresApproval = true,
            ApprovalFloor = ToolApprovalMode.EveryCall,
            Kind = Enum.GetValues<AIToolKind>().Last(),
            AccessSubject = AIToolAccessSubject.Create(AIToolAccessSubjectType.McpTool, "book", "crm", null, AIToolKind.Write, true),
        };

        (string Case, Action<AICompletionContext> Wrap)[] wraps =
        [
            ("recorded", context => AIConversationTools.RecordRuns(context, _ => { })),
            ("mocked", context => AIConversationTools.Mock(context, new Dictionary<string, string> { ["book"] = "Booked." })),
            ("replayed", context => AIConversationTools.Replay(context, [new AIToolRun { Name = "book", Arguments = "{}", Result = "Booked." }])),
            ("limited", context => AIConversationTools.LimitRunTime(context, TimeSpan.FromSeconds(1))),
        ];

        foreach (var (name, wrap) in wraps)
        {
            var context = new AICompletionContext();
            context.AdditionalProperties[FunctionInvocationAICompletionServiceHandler.ScopedEntriesKey] = new List<ToolRegistryEntry> { original };

            // Act
            wrap(context);

            // Assert
            var wrapped = Assert.Single((IReadOnlyList<ToolRegistryEntry>)context.AdditionalProperties[FunctionInvocationAICompletionServiceHandler.ScopedEntriesKey]);
            Assert.NotSame(original, wrapped);

            foreach (var property in typeof(ToolRegistryEntry).GetProperties().Where(property => property.Name != nameof(ToolRegistryEntry.CreateAsync)))
            {
                var expected = property.GetValue(original);

                // A property CrestApps.Core adds later must be given a value above, or this test would not see it lost.
                Assert.False(expected is null || expected.Equals(property.PropertyType.IsValueType ? Activator.CreateInstance(property.PropertyType) : null), $"Give {property.Name} a value in this test.");
                Assert.True(expected.Equals(property.GetValue(wrapped)), $"The {name} tool lost {property.Name}.");
            }
        }
    }

    [Fact]
    public void ConversationVariables_AreKeptOnTheSession_AndANullValueRemovesOne()
    {
        var session = new AIChatSession { SessionId = "s1" };

        Assert.True(session.SetConversationVariables([new("first_name", "Ada"), new("tier", "gold")]));
        Assert.False(session.SetConversationVariable("FIRST_NAME", "Ada"));
        Assert.True(session.SetConversationVariable("tier", null));

        var variables = session.GetConversationVariables();

        Assert.Equal("Ada", variables["first_name"]);
        Assert.False(variables.ContainsKey("tier"));
    }

    [Fact]
    public void ContextResolver_FillsConversationKeysAndVariables()
    {
        var session = new AIChatSession { SessionId = "s1" };
        session.SetConversationVariable("account_id", "A-42");

        using var scope = AIConversationScope.Begin(new AIConversationContext
        {
            Channel = AIConversationChannels.Phone,
            Session = session,
            CustomerAddress = "+17025550100",
            Contact = new ContentItem { ContentItemId = "contact1", DisplayText = "Ada Lovelace" },
        });

        var resolver = new AIConversationToolParameterContextResolver();

        Assert.True(resolver.TryResolve("conversation.customer_address", null, out var number));
        Assert.Equal("+17025550100", number);
        Assert.True(resolver.TryResolve("contact.name", null, out var name));
        Assert.Equal("Ada Lovelace", name);
        Assert.True(resolver.TryResolve("variables.account_id", null, out var account));
        Assert.Equal("A-42", account);
        Assert.False(resolver.TryResolve("variables.missing", null, out _));
    }

    [Fact]
    public void ContextResolver_ResolvesNothing_OutsideAConversation()
    {
        var resolver = new AIConversationToolParameterContextResolver();

        Assert.False(resolver.TryResolve("conversation.customer_address", null, out _));
    }

    [Fact]
    public void Scope_RestoresTheOuterConversation_WhenAnInnerOneEnds()
    {
        var outer = new AIConversationContext { Channel = AIConversationChannels.Sms };

        using (AIConversationScope.Begin(outer))
        {
            using (AIConversationScope.Begin(new AIConversationContext { Channel = AIConversationChannels.Phone }))
            {
                Assert.Equal(AIConversationChannels.Phone, AIConversationScope.Current.Channel);
            }

            Assert.Same(outer, AIConversationScope.Current);
        }

        Assert.Null(AIConversationScope.Current);
    }

    [Fact]
    public async Task Instructions_ReadVariablesTheConversationAndTheContact()
    {
        var session = new AIChatSession { SessionId = "s1" };
        session.SetConversationVariable("first_name", "Ada");

        var contact = new ContentItem { ContentItemId = "c1", ContentType = "Person", DisplayText = "Ada Lovelace" };
        contact.Content.TitlePart = new JsonObject { ["Title"] = "Countess" };

        var message = await RenderAsync(
            "Hi {{ Variables.first_name }} on {{ Conversation.Channel }}: {{ Contact.DisplayText }}, {{ Contact.Content.TitlePart.Title }}, {{ Session.SessionId }}.",
            new AIConversationContext { Channel = AIConversationChannels.Phone, Session = session, Contact = contact });

        Assert.Equal("Hi Ada on Phone: Ada Lovelace, Countess, s1.", message);
    }

    [Theory]
    [InlineData("{{ 'admin' | users_by_name }}")]
    [InlineData("{% assign user = 'admin' | users_by_name %}{{ user.Email }}")]
    [InlineData("{{ 'everyone' | query }}")]
    [InlineData("Greet {{ broken")]
    public async Task Instructions_ThatReachTheSite_OrDontParse_AreUsedAsWritten(string instructions)
        => Assert.Equal(instructions, await RenderAsync(instructions));

    [Fact]
    public async Task Instructions_WithoutLiquid_AreLeftAlone()
        => Assert.Equal("Be kind.", await RenderAsync("Be kind."));

    [Fact]
    public async Task OnlyTheAuthorsInstructions_AreRendered()
    {
        // The note about a customer, and anything else a handler adds, may repeat braces the customer wrote.
        var message = await RenderAsync("Answer {{ 7 | times: 6 }}.", before: "Persona {{ 1 | plus: 1 }}\n\n", after: "\n\nNote: {{ 7 | times: 6 }} {{ Contact.DisplayText }}");

        Assert.Equal("Persona {{ 1 | plus: 1 }}\n\nAnswer 42.\n\nNote: {{ 7 | times: 6 }} {{ Contact.DisplayText }}", message);
    }

    [Fact]
    public async Task ASystemMessageTheCallerSet_IsNotRendered()
    {
        var context = new AICompletionContext { SystemMessage = "Summarize: the customer wrote {{ 7 | times: 6 }}." };

        await Handler().BuiltAsync(new AICompletionContextBuiltContext(Profile("Answer {{ 7 | times: 6 }}."), context));

        Assert.Equal("Summarize: the customer wrote {{ 7 | times: 6 }}.", context.SystemMessage);
    }

    [Fact]
    public async Task TheInstructionsOfAChatInteraction_AreRenderedToo()
    {
        var context = new AICompletionContext { SystemMessage = "Answer {{ 7 | times: 6 }}." };

        await Handler().BuiltAsync(new AICompletionContextBuiltContext(new ChatInteraction { SystemMessage = "Answer {{ 7 | times: 6 }}." }, context));

        Assert.Equal("Answer 42.", context.SystemMessage);
    }

    private static async Task<string> RenderAsync(string instructions, AIConversationContext conversation = null, string before = null, string after = null)
    {
        var context = new AICompletionContext { SystemMessage = before + instructions + after };

        using (conversation is null ? default(IDisposable) : AIConversationScope.Begin(conversation))
        {
            await Handler().BuiltAsync(new AICompletionContextBuiltContext(Profile(instructions), context));
        }

        return context.SystemMessage;
    }

    private static AIConversationLiquidCompletionContextBuilderHandler Handler()
        => new(new AIProfileTextRenderer(LiquidTestClocks.In("Europe/Paris"), NullLogger<AIProfileTextRenderer>.Instance));

    private static AIProfile Profile(string instructions)
    {
        var profile = new AIProfile { ItemId = "p1", Name = "support" };
        profile.Put(new AIProfileMetadata { SystemMessage = instructions });

        return profile;
    }
}
