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
