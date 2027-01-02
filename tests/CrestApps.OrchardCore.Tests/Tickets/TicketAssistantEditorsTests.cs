using System.Reflection;
using CrestApps.Core;
using CrestApps.Core.AI.Models;
using CrestApps.Core.AI.Profiles;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.AI.Suggestions.Services;
using CrestApps.OrchardCore.Tests.AISuggestions.Evaluation;
using CrestApps.OrchardCore.Tests.Calendars;
using CrestApps.OrchardCore.Tests.Doubles;
using CrestApps.OrchardCore.Tickets;
using CrestApps.OrchardCore.Tickets.AI;
using CrestApps.OrchardCore.Tickets.Models;
using CrestApps.OrchardCore.Tickets.Services;
using CrestApps.OrchardCore.Tickets.ViewModels;
using CrestApps.OrchardCore.Timeline.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Display.Models;
using OrchardCore.ContentManagement.Metadata.Models;
using OrchardCore.DisplayManagement;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.Tests.Tickets;

/// <summary>
/// A ticket shows one AI panel and a desk one AI card, whether AI Suggestions is on or off.
/// </summary>
public sealed class TicketAssistantEditorsTests
{
    [Theory]
    [InlineData(false, false, "TicketPart_Assistant")]
    [InlineData(true, false, "AISuggestionsPanel")]
    [InlineData(false, true, null)]
    [InlineData(true, true, null)]
    public async Task ATicket_ShowsOnePanel_AndNoneOnADeskWithoutAnAssistant(bool suggestions, bool aiOff, string expected)
    {
        // Arrange
        var user = CalendarTestHarness.User("u-ann");
        var ticket = new ContentItem { ContentItemId = "t-1", ContentType = TicketsConstants.DefaultContentType };
        ticket.Apply(new TicketPart { DeskId = "support" });
        var desk = new TicketDesk { ItemId = "support", Name = "Support" };
        desk.Put(new TicketDeskAISettings { ProfileId = FakeTicketAssistant.ProfileId, Disabled = aiOff });
        var desks = new Mock<ICatalog<TicketDesk>>();
        desks.Setup(value => value.FindByIdAsync("support", It.IsAny<CancellationToken>())).ReturnsAsync(desk);
        var access = new Mock<ITicketAccessService>();
        access.Setup(value => value.CanAsync(user, ticket, It.IsAny<TicketOperation>(), It.IsAny<CancellationToken>())).ReturnsAsync(true);
        var assistant = FakeTicketAssistant.Create(desks.Object, Mock.Of<ICatalog<TicketPriority>>(), Mock.Of<ITimelineService>(), Mock.Of<ITicketService>(), _ => string.Empty, []);
        var driver = new TicketAssistantDisplayDriver(
            assistant,
            access.Object,
            new HttpContextAccessor { HttpContext = new DefaultHttpContext { User = user } },
            new EvaluationLocalizer<TicketAssistantDisplayDriver>(),
            suggestions: Services(suggestions).GetService<IAISuggestionService>());
        var context = new BuildPartDisplayContext(
            new ContentTypePartDefinition(nameof(TicketPart), new ContentPartDefinition(nameof(TicketPart)), []),
            new BuildDisplayContext(Mock.Of<IShape>(), TicketsConstants.DisplayTypes.DetailAdmin, string.Empty, Mock.Of<IShapeFactory>(), null, new PostedFormUpdateModel(null)));

        // Act
        var result = await driver.DisplayAsync(ticket.GetOrCreate<TicketPart>(), context);

        // Assert
        Assert.Equal(expected, ShapeType(result));
    }

    [Fact]
    public async Task ADesk_KeepsHowSureATriageMustBe_InTheAssistantsOwnSettings()
    {
        // Arrange
        var desk = new TicketDesk { ItemId = "support", Name = "Support" };

        // Act
        var updater = await SaveAsync(desk, suggestions: true, new TicketDeskAIViewModel { ProfileId = FakeTicketAssistant.ProfileId, ApplyPriority = true, ApplyFiling = true, ApplyFilingPercent = 85 });

        // Assert
        Assert.True(updater.ModelState.IsValid);
        Assert.True(desk.TryGet<TicketDeskAISettings>(out var settings));
        Assert.Equal(FakeTicketAssistant.ProfileId, settings.ProfileId);
        Assert.True(settings.ApplyPriority);
        Assert.Equal(0.85m, settings.AutoApplyConfidence);
    }

    [Theory]
    [InlineData(49)]
    [InlineData(101)]
    public async Task ADesk_RefusesAConfidenceOutOfRange(int percent)
    {
        // Arrange
        var desk = new TicketDesk { ItemId = "support", Name = "Support" };

        // Act
        var updater = await SaveAsync(desk, suggestions: true, new TicketDeskAIViewModel { ProfileId = FakeTicketAssistant.ProfileId, ApplyFiling = true, ApplyFilingPercent = percent });

        // Assert
        Assert.False(updater.ModelState.IsValid);
        Assert.False(desk.TryGet<TicketDeskAISettings>(out _));
    }

    [Fact]
    public async Task ADeskSavedWhileAISuggestionsIsOff_KeepsTheConfidenceItHad()
    {
        // Arrange: the form doesn't ask for it then.
        var desk = new TicketDesk { ItemId = "support", Name = "Support" };
        desk.Put(new TicketDeskAISettings { ProfileId = FakeTicketAssistant.ProfileId, AutoApplyConfidence = 0.9m });

        // Act
        await SaveAsync(desk, suggestions: false, new TicketDeskAIViewModel { ProfileId = FakeTicketAssistant.ProfileId, ApplyPriority = true });

        // Assert
        Assert.True(desk.TryGet<TicketDeskAISettings>(out var settings));
        Assert.True(settings.ApplyPriority);
        Assert.Equal(0.9m, settings.AutoApplyConfidence);
    }

    private static async Task<PostedFormUpdateModel> SaveAsync(TicketDesk desk, bool suggestions, TicketDeskAIViewModel posted)
    {
        var profiles = new Mock<IAIProfileManager>();
        profiles.Setup(value => value.FindByIdAsync(FakeTicketAssistant.ProfileId, It.IsAny<CancellationToken>())).ReturnsAsync(new AIProfile { ItemId = FakeTicketAssistant.ProfileId, Name = "Help desk", Type = AIProfileType.Chat });
        var driver = new TicketDeskAIDisplayDriver(
            profiles.Object,
            Mock.Of<ISiteService>(),
            new EvaluationLocalizer<TicketDeskAIDisplayDriver>(),
            suggestions: Services(suggestions).GetService<IAISuggestionService>());
        var context = PostedFormUpdateModel.CreateContext(posted);

        await driver.UpdateAsync(desk, context);

        return (PostedFormUpdateModel)context.Updater;
    }

    private static ServiceProvider Services(bool suggestions)
    {
        var services = new ServiceCollection();

        if (suggestions)
        {
            services.AddSingleton(Mock.Of<IAISuggestionService>());
        }

        return services.BuildServiceProvider();
    }

    private static string ShapeType(IDisplayResult result)
        => result is null ? null : (string)typeof(ShapeResult).GetField("_shapeType", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(Assert.IsAssignableFrom<ShapeResult>(result));
}
