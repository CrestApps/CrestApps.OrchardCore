using System.Text.Json;
using CrestApps.OrchardCore.Addresses.Models;
using CrestApps.OrchardCore.Tests.Calendars;
using CrestApps.OrchardCore.Tests.Doubles;
using CrestApps.OrchardCore.Tickets;
using CrestApps.OrchardCore.Tickets.AI;
using CrestApps.OrchardCore.Tickets.Core.Services;
using CrestApps.OrchardCore.Tickets.Models;
using CrestApps.OrchardCore.Tickets.Services;
using CrestApps.OrchardCore.Timeline.Models;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Tests.Tickets.AI;

/// <summary>
/// The reply tool with its arguments as a model sends them, JSON values, on the real ticket service and the observer
/// that e-mails requesters: an internal note stays on the site, and only a public reply reaches the requester.
/// </summary>
public sealed class AddTicketReplyToolTests
{
    [Theory]
    [InlineData("true")]
    [InlineData("\"true\"")]
    [InlineData("\"True\"")]
    public async Task AnInternalNote_IsKeptAsANote_AndSendsNoEmail(string isInternal)
    {
        // Arrange
        await using var kit = await CreateKitAsync();
        var ticketId = await OpenTicketAsync(kit);

        // Act
        await ReplyAsync(kit, $$"""{"ticket":"{{ticketId}}","body":"The customer is a slow payer.","internal":{{isInternal}}}""");

        // Assert
        var note = Assert.Single(await kit.EntriesAsync(ticketId), entry => entry.Body == "The customer is a slow payer.");
        Assert.Equal(TimelineVisibility.Internal, note.Visibility);
        Assert.Empty(ReplyEmails(kit));
    }

    [Theory]
    [InlineData("")]
    [InlineData(",\"internal\":false")]
    [InlineData(",\"internal\":\"false\"")]
    [InlineData(",\"internal\":null")]
    public async Task APublicReply_IsEmailedToTheRequester(string isInternal)
    {
        // Arrange
        await using var kit = await CreateKitAsync();
        var ticketId = await OpenTicketAsync(kit);

        // Act
        await ReplyAsync(kit, $$"""{"ticket":"{{ticketId}}","body":"Try the rear tray."{{isInternal}}}""");

        // Assert
        var reply = Assert.Single(await kit.EntriesAsync(ticketId), entry => entry.Body == "Try the rear tray.");
        Assert.Equal(TimelineVisibility.Public, reply.Visibility);
        Assert.Equal("lee@example.com", Assert.Single(ReplyEmails(kit)));
    }

    [Theory]
    [InlineData("\"yes\"")]
    [InlineData("1")]
    [InlineData("[true]")]
    public async Task AnInternalValueThatCannotBeRead_AddsNothing(string isInternal)
    {
        // Arrange
        await using var kit = await CreateKitAsync();
        var ticketId = await OpenTicketAsync(kit);

        // Act
        var answer = await ReplyAsync(kit, $$"""{"ticket":"{{ticketId}}","body":"The customer is a slow payer.","internal":{{isInternal}}}""");

        // Assert
        Assert.StartsWith("Nothing was added", answer, StringComparison.Ordinal);
        Assert.DoesNotContain(await kit.EntriesAsync(ticketId), entry => entry.Body == "The customer is a slow payer.");
        Assert.Empty(ReplyEmails(kit));
    }

    [Theory]
    [InlineData("isInternal")]
    [InlineData("Internal")]
    public async Task AMisspelledArgument_AddsNothing(string name)
    {
        // Arrange
        await using var kit = await CreateKitAsync();
        var ticketId = await OpenTicketAsync(kit);

        // Act
        var answer = await ReplyAsync(kit, $$"""{"ticket":"{{ticketId}}","body":"The customer is a slow payer.","{{name}}":true}""");

        // Assert
        Assert.StartsWith($"Nothing was added: '{name}'", answer, StringComparison.Ordinal);
        Assert.DoesNotContain(await kit.EntriesAsync(ticketId), entry => entry.Body == "The customer is a slow payer.");
        Assert.Empty(ReplyEmails(kit));
    }

    private static Task<TicketKit> CreateKitAsync()
        => TicketKit.CreateAsync(configureServices: services => services
            .AddSingleton(RecipeRoundTrip.Localizer<TicketEmailObserver>())
            .AddSingleton<ILocalClock>(new FixedOffsetLocalClock(() => CalendarTestHarness.Now, TimeSpan.Zero))
            .AddScoped<ITicketObserver, TicketEmailObserver>());

    private static async Task<string> OpenTicketAsync(TicketKit kit)
    {
        var result = await kit.RunAsync(services => services.GetRequiredService<ITicketService>().CreateAsync(new TicketCreateRequest
        {
            Subject = "Printer jams",
            Body = "It jams on every page.",
            DeskId = "support",
            RequesterContact = new ContactInfo { Name = "Lee", Email = "lee@example.com" },
            Channel = TicketsConstants.Channels.Agent,
        }, TestContext.Current.CancellationToken));

        Assert.True(result.Succeeded);

        return result.Ticket.ContentItemId;
    }

    private static Task<string> ReplyAsync(TicketKit kit, string json)
        => kit.RunAsync(async services =>
        {
            var arguments = JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(json);

            return (await new AddTicketReplyTool().InvokeAsync(
                new AIFunctionArguments(arguments.ToDictionary(argument => argument.Key, argument => (object)argument.Value)) { Services = services },
                TestContext.Current.CancellationToken))?.ToString();
        });

    private static string[] ReplyEmails(TicketKit kit)
        => [.. kit.Sender.Sent.Where(sent => sent.Email.Kind == TicketsConstants.EmailKinds.Reply).Select(sent => sent.Email.To)];
}
