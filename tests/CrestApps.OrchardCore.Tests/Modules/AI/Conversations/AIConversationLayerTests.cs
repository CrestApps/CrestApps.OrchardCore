using System.Text.Encodings.Web;
using CrestApps.Core.AI.Completions;
using CrestApps.Core.AI.Handlers;
using CrestApps.Core.AI.Models;
using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.AI.Core.Conversations;
using CrestApps.OrchardCore.AI.Core.Handlers;
using Fluid;
using Fluid.Values;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using OrchardCore.ContentManagement;
using OrchardCore.Liquid;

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
            [AIConversationTools.SystemTool("endCall", "Ends the call.")],
            TestContext.Current.CancellationToken);

        Assert.Equal(["lookup", "endCall"], entries.Select(entry => entry.Name));
        Assert.Same(entries, context.AdditionalProperties[FunctionInvocationAICompletionServiceHandler.ScopedEntriesKey]);
    }

    [Fact]
    public async Task AttachAsync_DoesNotOfferASystemToolTwice()
    {
        var registry = new Mock<IToolRegistry>();
        registry.Setup(x => x.GetAllAsync(It.IsAny<AICompletionContext>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([AIConversationTools.SystemTool("endCall", "Ends the call.")]);

        var entries = await AIConversationTools.AttachAsync(
            registry.Object,
            new AICompletionContext(),
            [AIConversationTools.SystemTool("endCall", "Ends the call.")],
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
            [AIConversationTools.SystemTool("endCall", "Ends the call.")],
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
        };

        (string Case, Action<AICompletionContext> Wrap)[] wraps =
        [
            ("recorded", context => AIConversationTools.RecordRuns(context, _ => { })),
            ("mocked", context => AIConversationTools.Mock(context, new Dictionary<string, string> { ["book"] = "Booked." })),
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
    public async Task TemplateProperties_LetASystemMessageReadVariablesAndTheConversation()
    {
        var session = new AIChatSession { SessionId = "s1" };
        session.SetConversationVariable("first_name", "Ada");

        var properties = AIConversationLiquidCompletionContextBuilderHandler.BuildProperties(
            new AIConversationContext { Channel = AIConversationChannels.Phone, Session = session },
            new AIProfile());

        var options = TemplateOptions.Default;

        var parser = new FluidParser();
        Assert.True(parser.TryParse("Hi {{ Variables.first_name }} on {{ Conversation.Channel }}", out var template, out var error), error);

        var templateContext = new TemplateContext(options);

        foreach (var (name, value) in properties)
        {
            templateContext.SetValue(name, value);
        }

        Assert.Equal("Hi Ada on Phone", await template.RenderAsync(templateContext));
    }

    [Fact]
    public async Task Handler_RendersASystemMessageWithLiquid_AndLeavesPlainTextAlone()
    {
        var liquid = new Mock<ILiquidTemplateManager>();
        liquid.Setup(x => x.RenderStringAsync(It.IsAny<string>(), It.IsAny<TextEncoder>(), It.IsAny<object>(), It.IsAny<IEnumerable<KeyValuePair<string, FluidValue>>>()))
            .ReturnsAsync("rendered");

        var handler = new AIConversationLiquidCompletionContextBuilderHandler(liquid.Object, NullLogger<AIConversationLiquidCompletionContextBuilderHandler>.Instance);

        var plain = new AICompletionContext { SystemMessage = "Be kind." };
        await handler.BuiltAsync(new AICompletionContextBuiltContext(new AIProfile(), plain));
        Assert.Equal("Be kind.", plain.SystemMessage);

        var templated = new AICompletionContext { SystemMessage = "Greet {{ Variables.first_name }}." };
        await handler.BuiltAsync(new AICompletionContextBuiltContext(new AIProfile(), templated));
        Assert.Equal("rendered", templated.SystemMessage);
    }

    [Fact]
    public async Task Handler_KeepsTheMessageAsWritten_WhenTheTemplateFails()
    {
        var liquid = new Mock<ILiquidTemplateManager>();
        liquid.Setup(x => x.RenderStringAsync(It.IsAny<string>(), It.IsAny<TextEncoder>(), It.IsAny<object>(), It.IsAny<IEnumerable<KeyValuePair<string, FluidValue>>>()))
            .ThrowsAsync(new InvalidOperationException("bad template"));

        var handler = new AIConversationLiquidCompletionContextBuilderHandler(liquid.Object, NullLogger<AIConversationLiquidCompletionContextBuilderHandler>.Instance);

        var context = new AICompletionContext { SystemMessage = "Greet {{ broken" };
        await handler.BuiltAsync(new AICompletionContextBuiltContext(new AIProfile(), context));

        Assert.Equal("Greet {{ broken", context.SystemMessage);
    }
}
