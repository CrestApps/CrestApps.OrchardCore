using System.Text.Json.Nodes;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Tickets;
using CrestApps.OrchardCore.Tickets.Core.Services;
using CrestApps.OrchardCore.Tickets.Models;
using CrestApps.OrchardCore.Tickets.Services;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using OrchardCore.ContentManagement;

namespace CrestApps.OrchardCore.Tests.Tickets;

/// <summary>
/// Opening a ticket from a ticket template (WP04-T01) on the real ticket service: the template's field values, starting
/// status, checklist and child tickets, and a request for another ticket type refused.
/// </summary>
public sealed class TicketTemplateServiceTests
{
    [Fact]
    public async Task Apply_SetsFieldsAndChildren()
    {
        // Arrange
        await using var kit = await CreateKitAsync();
        var template = NewStarter();

        // Act
        var result = await kit.RunAsync(services => services.GetRequiredService<ITicketTemplateService>().ApplyAsync(template, new TicketCreateRequest
        {
            ContentType = TicketsConstants.DefaultContentType,
            Channel = TicketsConstants.Channels.Agent,
        }, cancellationToken: TestContext.Current.CancellationToken));
        var ticket = await kit.GetAsync(result.Ticket.ContentItemId);
        var children = new List<ContentItem>();

        foreach (var child in result.Children)
        {
            children.Add(await kit.GetAsync(child.ContentItemId));
        }

        var entries = await kit.EntriesAsync(ticket.ContentItemId);

        // Assert: the ticket has the template's values and fields, its starting status and its checklist.
        Assert.True(result.Succeeded, string.Join("; ", result.Errors));
        Assert.Empty(result.Warnings);
        Assert.Equal("New starter: Robin", ticket.DisplayText);
        Assert.Equal("Dell 7440", ticket.Content["Ticket"]["Model"]["Text"].ToString());
        Assert.Equal(TicketKit.Open.ItemId, ticket.GetOrCreate<TicketPart>().StatusId);
        Assert.Equal(TicketKit.Urgent.ItemId, ticket.GetOrCreate<TicketPart>().PriorityId);
        Assert.Equal(90, ticket.GetOrCreate<TicketPart>().EstimatedMinutes);
        Assert.Contains(entries, entry => entry.Kind == TicketsConstants.EntryKinds.Note && entry.Body.Contains("- [ ] Order the laptop", StringComparison.Ordinal) && entry.Body.Contains("- [ ] Create the account", StringComparison.Ordinal));

        // The children opened on the parent's desk, each linked to it as its parent, the second with its own priority.
        Assert.Equal(["Order the laptop", "Create the account"], children.Select(child => child.DisplayText));
        Assert.All(children, child => Assert.Contains(child.GetOrCreate<TicketPart>().Links, link => link.Kind == TicketLinkKinds.Parent && link.Record.Id == ticket.ContentItemId));
        Assert.All(children, child => Assert.Equal("support", child.GetOrCreate<TicketPart>().DeskId));
        Assert.Equal(TicketKit.Urgent.ItemId, children[0].GetOrCreate<TicketPart>().PriorityId);
        Assert.Equal(TicketKit.Normal.ItemId, children[1].GetOrCreate<TicketPart>().PriorityId);
        Assert.Equal(30, children[1].GetOrCreate<TicketPart>().EstimatedMinutes);
    }

    [Fact]
    public async Task Apply_OtherType_Refused()
    {
        // Arrange
        await using var kit = await CreateKitAsync();
        var template = NewStarter();

        // Act
        var result = await kit.RunAsync(services => services.GetRequiredService<ITicketTemplateService>().ApplyAsync(template, new TicketCreateRequest
        {
            ContentType = "Incident",
            Subject = "Printer jams",
        }, cancellationToken: TestContext.Current.CancellationToken));

        // Assert: refused before anything was opened.
        Assert.False(result.Succeeded);
        Assert.Contains("Incident", Assert.Single(result.Errors), StringComparison.Ordinal);
        Assert.Null(result.Ticket);
        Assert.DoesNotContain("Created", kit.Observers.Events);
    }

    [Fact]
    public async Task Apply_RequestValuesWin()
    {
        // Arrange
        await using var kit = await CreateKitAsync();
        var template = NewStarter();

        // Act
        var result = await kit.RunAsync(services => services.GetRequiredService<ITicketTemplateService>().ApplyAsync(template, new TicketCreateRequest
        {
            Subject = "New starter: Sam",
            PriorityId = TicketKit.Normal.ItemId,
        }, cancellationToken: TestContext.Current.CancellationToken));
        var ticket = await kit.GetAsync(result.Ticket.ContentItemId);

        // Assert
        Assert.Equal("New starter: Sam", ticket.DisplayText);
        Assert.Equal(TicketKit.Normal.ItemId, ticket.GetOrCreate<TicketPart>().PriorityId);
    }

    private static Task<TicketKit> CreateKitAsync()
        => TicketKit.CreateAsync(configureServices: services =>
        {
            services.AddSingleton(new Mock<ICatalog<TicketTemplate>>().Object);
            services.AddScoped<ITicketTemplateService, DefaultTicketTemplateService>();
        });

    private static TicketTemplate NewStarter()
        => new()
        {
            ItemId = "4tktemplate000000000000000",
            Name = "New starter",
            TicketType = TicketsConstants.DefaultContentType,
            Subject = "New starter: Robin",
            Body = "Robin starts on Monday.",
            DeskId = "support",
            PriorityId = TicketKit.Urgent.ItemId,
            StatusId = TicketKit.Open.ItemId,
            EstimatedMinutes = 90,
            FieldValues = new JsonObject
            {
                ["Ticket"] = new JsonObject { ["Model"] = new JsonObject { ["Text"] = "Dell 7440" } },
            },
            ChecklistItems = ["Order the laptop", "Create the account"],
            Children =
            [
                new TicketTemplateChild { Subject = "Order the laptop" },
                new TicketTemplateChild { Subject = "Create the account", PriorityId = TicketKit.Normal.ItemId, EstimatedMinutes = 30 },
            ],
        };
}
