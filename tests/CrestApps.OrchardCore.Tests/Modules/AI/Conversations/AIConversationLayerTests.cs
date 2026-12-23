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
