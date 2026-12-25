using System.Text.Json.Nodes;
using CrestApps.Core.Services;
using CrestApps.Core.Templates.Services;
using CrestApps.OrchardCore.AI.Suggestions.Core.Services;
using CrestApps.OrchardCore.AI.Suggestions.Models;
using CrestApps.OrchardCore.AI.Suggestions.Services;
using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.Tests.AISuggestions.Evaluation;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Tests.AISuggestions;

/// <summary>
/// A model that fails gives the user a message and stores no suggestion (security gap G13).
/// </summary>
public sealed class AISuggestionModelFailureTests
{
    [Fact]
    public async Task AModelThatFails_GivesAMessage_AndStoresNothing()
    {
        var model = new Mock<IAISuggestionModel>();
        model.Setup(value => value.IsAvailableAsync(It.IsAny<CancellationToken>())).ReturnsAsync(true);
        model.Setup(value => value.CompleteAsync(It.IsAny<AIModelPrompt>(), It.IsAny<CancellationToken>())).ThrowsAsync(new HttpRequestException("The model is down."));
        var templates = new Mock<ITemplateService>();
        templates.Setup(value => value.RenderAsync(It.IsAny<string>(), It.IsAny<IDictionary<string, object>>(), It.IsAny<CancellationToken>())).ReturnsAsync("Suggest a reply.");
        var manager = new Mock<ICatalogManager<AISuggestion>>();
        var service = new DefaultAISuggestionService(
            manager.Object,
            model.Object,
            new ServiceCollection().AddSingleton(templates.Object).BuildServiceProvider(),
            Mock.Of<IClock>(),
            NullLogger<DefaultAISuggestionService>.Instance,
            new EvaluationLocalizer<DefaultAISuggestionService>());

        var result = await service.SuggestAsync(new AISuggestionRequest { Kind = "TicketReply", Subject = new RecordRef("Ticket", "t-1"), UserId = "user-1", TemplateId = "ticket-reply", Input = "Help" }, TestContext.Current.CancellationToken);

        Assert.False(result.Succeeded);
        Assert.Equal("The AI model isn't available right now. Try again later.", result.Error);
        manager.Verify(value => value.CreateAsync(It.IsAny<AISuggestion>(), It.IsAny<CancellationToken>()), Times.Never);
        manager.Verify(value => value.NewAsync(It.IsAny<JsonNode>(), It.IsAny<CancellationToken>()), Times.Never);
    }
}
