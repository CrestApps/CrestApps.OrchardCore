using System.Text.Json.Nodes;
using CrestApps.Core.Models;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Tests.Doubles;
using CrestApps.OrchardCore.Tickets;
using CrestApps.OrchardCore.Tickets.Core.Handlers;
using CrestApps.OrchardCore.Tickets.Models;
using CrestApps.OrchardCore.Tickets.Templates;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using OrchardCore.ContentManagement.Metadata;
using OrchardCore.ContentManagement.Metadata.Models;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Tests.Tickets;

/// <summary>
/// The service operations records (WP04) travel between sites: a deployment plan writes them and their recipe step reads
/// them back the same.
/// </summary>
public sealed class TicketServiceOpsRoundTripTests
{
    [Fact]
    public async Task TicketTemplates_ExportThenImport_GivesTheSameTemplates()
    {
        // Arrange
        var source = Manager<TicketTemplate>(provider => new TicketTemplateHandler(Definitions(), RecipeRoundTrip.Localizer<TicketTemplateHandler>()));
        var template = await source.NewAsync(cancellationToken: TestContext.Current.CancellationToken);
        template.Name = "New starter";
        template.TicketType = TicketsConstants.DefaultContentType;
        template.Subject = "New starter";
        template.EstimatedMinutes = 90;
        template.FieldValues = new JsonObject { ["Ticket"] = new JsonObject { ["Model"] = new JsonObject { ["Text"] = "Dell 7440" } } };
        template.ChecklistItems = ["Order the laptop"];
        template.Children = [new TicketTemplateChild { Subject = "Create the account", EstimatedMinutes = 30 }];
        await source.CreateAsync(template, TestContext.Current.CancellationToken);
        var target = Manager<TicketTemplate>(provider => new TicketTemplateHandler(Definitions(), RecipeRoundTrip.Localizer<TicketTemplateHandler>()));

        // Act
        var step = await RecipeRoundTrip.ExportAsync(new TicketTemplatesDeploymentSource(source), new TicketTemplatesDeploymentStep());
        var errors = await RecipeRoundTrip.RunAsync(new TicketTemplatesRecipeStep(target), step);
        var imported = Assert.Single(await target.GetAllAsync(TestContext.Current.CancellationToken));

        // Assert
        Assert.Empty(errors);
        Assert.Equal(template.ItemId, imported.ItemId);
        Assert.Equal("New starter", imported.Name);
        Assert.Equal(90, imported.EstimatedMinutes);
        Assert.Equal("Dell 7440", imported.FieldValues["Ticket"]["Model"]["Text"].GetValue<string>());
        Assert.Equal(["Order the laptop"], imported.ChecklistItems);
        Assert.Equal("Create the account", Assert.Single(imported.Children).Subject);
    }

    [Fact]
    public async Task RecurringTicketSchedules_ExportThenImport_KeepTheOccurrencesHandled()
    {
        // Arrange
        var source = Manager<RecurringTicketSchedule>();
        var schedule = await source.NewAsync(cancellationToken: TestContext.Current.CancellationToken);
        schedule.Name = "Monthly server check";
        schedule.TemplateId = "4tktemplate000000000000000";
        schedule.RecurrenceRule = "FREQ=MONTHLY;BYMONTHDAY=1";
        schedule.StartsOn = new DateOnly(2026, 12, 1);
        schedule.TimeOfDay = new TimeOnly(9, 0);
        schedule.TimeZoneId = "America/New_York";
        schedule.LeadDays = 2;
        schedule.WhenPreviousOpen = RecurringTicketWhenPreviousOpen.Skip;
        schedule.LastOccurrence = new DateTime(2026, 12, 1, 9, 0, 0);
        schedule.OccurrenceCount = 1;
        await source.CreateAsync(schedule, TestContext.Current.CancellationToken);
        var target = Manager<RecurringTicketSchedule>();

        // Act
        var step = await RecipeRoundTrip.ExportAsync(new global::CrestApps.OrchardCore.Tickets.Recurring.RecurringTicketSchedulesDeploymentSource(source), new global::CrestApps.OrchardCore.Tickets.Recurring.RecurringTicketSchedulesDeploymentStep());
        var errors = await RecipeRoundTrip.RunAsync(new global::CrestApps.OrchardCore.Tickets.Recurring.RecurringTicketSchedulesRecipeStep(target), step);
        var imported = Assert.Single(await target.GetAllAsync(TestContext.Current.CancellationToken));

        // Assert
        Assert.Empty(errors);
        Assert.Equal("FREQ=MONTHLY;BYMONTHDAY=1", imported.RecurrenceRule);
        Assert.Equal(new DateOnly(2026, 12, 1), imported.StartsOn);
        Assert.Equal(new TimeOnly(9, 0), imported.TimeOfDay);
        Assert.Equal(RecurringTicketWhenPreviousOpen.Skip, imported.WhenPreviousOpen);
        Assert.Equal(new DateTime(2026, 12, 1, 9, 0, 0), imported.LastOccurrence);
        Assert.Equal(2, imported.LeadDays);
    }

    [Fact]
    public async Task EscalationChains_ExportThenImport_KeepTheStepsAndTheirIds()
    {
        // Arrange
        var desks = new InMemoryCatalog<TicketDesk>();
        desks.Entries.Add(new TicketDesk { ItemId = "support", Name = "Support" });
        ICatalogEntryHandler<TicketEscalationChain> Handler(IServiceProvider services)
            => new TicketEscalationChainHandler(desks, new InMemoryCatalog<TicketEscalationChain>(), RecipeRoundTrip.Localizer<TicketEscalationChainHandler>());
        var source = Manager<TicketEscalationChain>(Handler);
        var chain = await source.NewAsync(cancellationToken: TestContext.Current.CancellationToken);
        chain.Name = "Support escalations";
        chain.DeskId = "support";
        chain.Steps = [new TicketEscalationStep { Name = "Tell the lead", Trigger = TicketEscalationTrigger.Warning, NotifyTeamLead = true }];
        await source.CreateAsync(chain, TestContext.Current.CancellationToken);
        var target = Manager<TicketEscalationChain>(Handler);

        // Act
        var step = await RecipeRoundTrip.ExportAsync(new global::CrestApps.OrchardCore.Tickets.Escalations.TicketEscalationChainsDeploymentSource(source), new global::CrestApps.OrchardCore.Tickets.Escalations.TicketEscalationChainsDeploymentStep());
        var errors = await RecipeRoundTrip.RunAsync(new global::CrestApps.OrchardCore.Tickets.Escalations.TicketEscalationChainsRecipeStep(target), step);
        var imported = Assert.Single(await target.GetAllAsync(TestContext.Current.CancellationToken));

        // Assert: the step's id, given on save, travels with it, so tickets that ran it don't run it again.
        Assert.Empty(errors);
        Assert.NotNull(chain.Steps[0].Id);
        Assert.Equal(chain.Steps[0].Id, Assert.Single(imported.Steps).Id);
        Assert.Equal(TicketEscalationTrigger.Warning, imported.Steps[0].Trigger);
        Assert.True(imported.Steps[0].NotifyTeamLead);
        Assert.Equal("support", imported.DeskId);
    }

    internal static ICatalogManager<T> Manager<T>(Func<IServiceProvider, ICatalogEntryHandler<T>> handler = null)
        where T : CatalogItem, ITicketSettingsRecord, new()
    {
        var store = new InMemoryCatalog<T>();
        var services = new ServiceCollection().BuildServiceProvider();
        var clock = new Mock<IClock>();
        clock.SetupGet(value => value.UtcNow).Returns(new DateTime(2026, 11, 16, 17, 0, 0, DateTimeKind.Utc));

        List<ICatalogEntryHandler<T>> handlers = [new TicketSettingsRecordHandler<T>(store, clock.Object, services, RecipeRoundTrip.Localizer<TicketSettingsRecordHandler<T>>())];

        if (handler is not null)
        {
            handlers.Add(handler(services));
        }

        return new CatalogManager<T>(store, handlers, NullLogger<CatalogManager<T>>.Instance);
    }

    internal static IContentDefinitionManager Definitions()
    {
        var ticket = new ContentTypeDefinition(
            TicketsConstants.DefaultContentType,
            TicketsConstants.DefaultContentType,
            [new ContentTypePartDefinition(TicketsConstants.PartName, new ContentPartDefinition(TicketsConstants.PartName, [], []), [])],
            []);
        var definitions = new Mock<IContentDefinitionManager>();
        definitions.Setup(manager => manager.GetTypeDefinitionAsync(It.IsAny<string>()))
            .ReturnsAsync((string name) => name == ticket.Name ? ticket : null);

        return definitions.Object;
    }
}
