using System.Text.Encodings.Web;
using System.Text.Json.Nodes;
using CrestApps.OrchardCore.AI.Suggestions.Services;
using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.Tests.AISuggestions.Evaluation;
using CrestApps.OrchardCore.Tickets;
using CrestApps.OrchardCore.Tickets.AI;
using CrestApps.OrchardCore.Tickets.AI.Suggestions;
using CrestApps.OrchardCore.Tickets.Models;
using CrestApps.OrchardCore.Tickets.Services;
using CrestApps.OrchardCore.Timeline.Services;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using OrchardCore.ContentManagement;
using OrchardCore.Workflows.Models;
using OrchardCore.Workflows.Services;

namespace CrestApps.OrchardCore.Tests.AISuggestions;

/// <summary>
/// A ticket of a desk whose AI assistant is off never reaches an AI provider: not through a suggestion, a workflow, a
/// source of another ticket's answer, or a person's time suggestions.
/// </summary>
public sealed class TicketAIOffTests
{
    [Theory]
    [InlineData(TicketTriageKind.KindName)]
    [InlineData(TicketDraftReplyKind.KindName)]
    [InlineData(TicketSummaryKind.KindName)]
    [InlineData(TicketResolutionKind.KindName)]
    public async Task ASuggestion_IsNeitherOfferedNorAsked(string name)
    {
        // Arrange: the same user and ticket, on a desk with an assistant and on one without.
        var context = new AISuggestionContext { SubjectId = TicketAIEvaluationWorld.TicketId };
        var on = World(aiOff: false);
        var off = World(aiOff: true);

        // Act
        context.User = on.User;
        var offeredOn = await Kind(name, on, aiOff: false).CanSuggestAsync(context, TestContext.Current.CancellationToken);
        await Kind(name, on, aiOff: false).SuggestAsync(context, TestContext.Current.CancellationToken);

        context.User = off.User;
        var offeredOff = await Kind(name, off, aiOff: true).CanSuggestAsync(context, TestContext.Current.CancellationToken);
        var refused = await Kind(name, off, aiOff: true).SuggestAsync(context, TestContext.Current.CancellationToken);

        // Assert
        Assert.True(offeredOn);
        Assert.NotEmpty(on.Prompts);
        Assert.False(offeredOff);
        Assert.False(refused.Succeeded);
        Assert.Empty(off.Prompts);
        Assert.Empty(off.Saved);
    }

    [Fact]
    public async Task TheTriageTask_Fails_AndLeavesTheTicketAlone()
    {
        // Arrange
        var world = World(aiOff: true);
        var (task, context) = CreateTask(world, aiOff: true);

        // Act
        var result = await task.ExecuteAsync(context, null);

        // Assert
        Assert.Equal(["Failed"], result.Outcomes);
        Assert.Empty(world.Prompts);
        Assert.Empty(world.Updates);
        world.Tickets.Verify(value => value.ReplyAsync(It.IsAny<string>(), It.IsAny<TicketReply>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task TheTriageTask_OfADeskWithAnAssistant_NotesTheTriage_AndSaysWhichSuggestionItKept()
    {
        // Arrange
        var world = World(aiOff: false);
        var (task, context) = CreateTask(world, aiOff: false);

        // Act
        var result = await task.ExecuteAsync(context, null);

        // Assert
        Assert.Equal(["Done"], result.Outcomes);
        Assert.Equal(Assert.Single(world.Saved).ItemId, context.Output["SuggestionId"]);
        Assert.False(Assert.IsType<bool>(context.Output["Applied"]));
        Assert.StartsWith("Triage: ", Assert.IsType<string>(context.Output["Triage"]), StringComparison.Ordinal);
        world.Tickets.Verify(value => value.ReplyAsync(TicketAIEvaluationWorld.TicketId, It.Is<TicketReply>(reply => reply.IsInternal), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ASolvedTicket_IsASourceOnlyWhenItsOwnDeskHasAnAssistant(bool aiOff)
    {
        // Arrange: another ticket of the account, on the desk of the case.
        var world = World(aiOff);
        world.Ticket.Alter<TicketPart>(part => part.AccountId = "acc-acme");
        var solved = new ContentItem { ContentItemId = "t-solved", ContentType = TicketsConstants.DefaultContentType, DisplayText = "Printer prints blank pages" };
        solved.Apply(new TicketPart { Number = "900", DeskId = TicketAIEvaluationWorld.DeskId, AccountId = "acc-acme", StatusCategory = TicketStatusCategory.Solved });
        world.Tickets.Setup(value => value.ListAsync(It.IsAny<TicketScopedQuery>(), It.IsAny<CancellationToken>())).ReturnsAsync(((IReadOnlyList<ContentItem>)[solved], 1));
        var access = new Mock<ITicketAccessService>();
        access.Setup(value => value.CanAsync(world.User, solved, TicketOperation.ViewAssigned, It.IsAny<CancellationToken>())).ReturnsAsync(true);
        var provider = new SolvedTicketAISourceProvider(world.Tickets.Object, access.Object, world.Services.GetRequiredService<ITimelineService>(), world.Models);

        // Act
        var sources = await provider.FindAsync(new TicketAISourceQuery { Ticket = world.Ticket, User = world.User, Text = "printer blank pages" }, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(aiOff ? 0 : 1, sources.Count);
    }

    [Theory]
    [InlineData(false, true)]
    [InlineData(true, false)]
    public async Task WhatAPersonWroteOnATicket_IsReadForTimeOnlyWhenItsDeskHasAnAssistant(bool aiOff, bool read)
    {
        // Arrange
        var world = World(aiOff);
        var rule = new TicketTimeActivityTextRule(world.Tickets.Object, world.Models);

        // Act and Assert
        Assert.Equal(read, await rule.MayReadAsync(new RecordRef(TicketsConstants.RecordKind, TicketAIEvaluationWorld.TicketId), TestContext.Current.CancellationToken));

        // A ticket that is gone isn't read; other records are not this rule's to refuse.
        Assert.False(await rule.MayReadAsync(new RecordRef(TicketsConstants.RecordKind, "t-gone"), TestContext.Current.CancellationToken));
        Assert.True(await rule.MayReadAsync(new RecordRef("Project", "p-1"), TestContext.Current.CancellationToken));
    }

    private static TicketAIEvaluationWorld World(bool aiOff)
        => TicketAIEvaluationWorld.Create(Input(), TicketTriageEvaluationTests.FakeTriageModel, aiOff);

    private static JsonObject Input()
        => AIEvaluationKit.LoadCases("ticket-triage.json").Single(item => AIEvaluationKit.String(item, "id") == "phishing-password-entered")["input"]!.AsObject();

    private static IAISuggestionKind Kind(string name, TicketAIEvaluationWorld world, bool aiOff)
        => name switch
        {
            TicketTriageKind.KindName => TicketTriageEvaluationTests.CreateKind(world, Input()["options"]!, aiOff: aiOff),
            TicketDraftReplyKind.KindName => new TicketDraftReplyKind(world.Reader, world.SourceProviders, world.Suggestions, new EvaluationLocalizer<TicketDraftReplyKind>()),
            TicketSummaryKind.KindName => new TicketSummaryKind(world.Reader, world.Suggestions, new EvaluationLocalizer<TicketSummaryKind>()),
            _ => new TicketResolutionKind(world.Reader, world.SourceProviders, world.Suggestions, new EvaluationLocalizer<TicketResolutionKind>()),
        };

    private static (TriageTicketTask Task, WorkflowExecutionContext Context) CreateTask(TicketAIEvaluationWorld world, bool aiOff)
    {
        var expressions = new Mock<IWorkflowExpressionEvaluator>();
        expressions.Setup(value => value.EvaluateAsync(It.IsAny<WorkflowExpression<string>>(), It.IsAny<WorkflowExecutionContext>(), It.IsAny<TextEncoder>())).ReturnsAsync(TicketAIEvaluationWorld.TicketId);

        var services = new ServiceCollection()
            .AddSingleton(world.Tickets.Object)
            .AddSingleton(world.Assistant)
            .AddSingleton(TicketTriageEvaluationTests.CreateKind(world, Input()["options"]!, aiOff: aiOff))
            .BuildServiceProvider();
        var context = new WorkflowExecutionContext(new WorkflowType { WorkflowTypeId = "t1" }, new Workflow { WorkflowId = "w1" }, new Dictionary<string, object>(), new Dictionary<string, object>(), new Dictionary<string, object>(), [], null, []);

        return (new TriageTicketTask(services, expressions.Object, new EvaluationLocalizer<TriageTicketTask>()), context);
    }
}
