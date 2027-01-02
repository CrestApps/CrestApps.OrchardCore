using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.Tickets;
using CrestApps.OrchardCore.Tickets.Core.Indexes;
using CrestApps.OrchardCore.Tickets.Core.Services;
using CrestApps.OrchardCore.Tickets.Models;
using CrestApps.OrchardCore.Tickets.Services;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.ContentManagement;
using YesSql;

namespace CrestApps.OrchardCore.Tests.Tickets;

/// <summary>
/// How ticket links behave before they move onto the shared record links (WP01-T02), written against the tickets' own
/// link index so the move keeps them: a link is kept on the ticket that made it and the linked ticket finds it, a new
/// kind or a removal shows on the other ticket at once, and merging an incident keeps its links on it while its problem
/// stops counting it as open.
/// </summary>
public sealed class TicketLinkCharacterizationTests
{
    [Fact]
    public async Task ALink_IsKeptOnTheTicketThatMadeIt_AndTheLinkedTicketFindsIt()
    {
        // Arrange
        await using var kit = await TicketKit.CreateAsync();
        var problem = (await kit.CreateAsync("Mail server down")).Ticket.ContentItemId;
        var incident = (await kit.CreateAsync("Can't send mail")).Ticket.ContentItemId;

        // Act
        await LinkAsync(kit, incident, problem, TicketLinkKinds.Problem);

        // Assert
        Assert.Contains((await kit.GetAsync(incident)).GetOrCreate<TicketPart>().Links, link => link.Record == Ticket(problem) && link.Kind == TicketLinkKinds.Problem);
        Assert.Empty((await kit.GetAsync(problem)).GetOrCreate<TicketPart>().Links);
        Assert.Equal([incident], await OpenIncidentsAsync(kit, problem));
        Assert.Equal([incident], await LinkingAsync(kit, problem, TicketLinkKinds.Problem));
    }

    [Fact]
    public async Task ANewKind_OrARemoval_ShowsOnTheLinkedTicket()
    {
        // Arrange
        await using var kit = await TicketKit.CreateAsync();
        var problem = (await kit.CreateAsync("Mail server down")).Ticket.ContentItemId;
        var incident = (await kit.CreateAsync("Can't send mail")).Ticket.ContentItemId;
        await LinkAsync(kit, incident, problem, TicketLinkKinds.Problem);

        // Act
        await LinkAsync(kit, incident, problem, TicketLinkKinds.Related);
        var afterNewKind = await OpenIncidentsAsync(kit, problem);
        var related = await LinkingAsync(kit, problem, TicketLinkKinds.Related);
        await LinkAsync(kit, incident, problem, kind: null);

        // Assert
        Assert.Empty(afterNewKind);
        Assert.Equal([incident], related);
        Assert.Empty((await kit.GetAsync(incident)).GetOrCreate<TicketPart>().Links);
        Assert.Empty(await LinkingAsync(kit, problem, TicketLinkKinds.Related));
    }

    [Fact]
    public async Task MergingAnIncident_KeepsItsLinks_AndItsProblemNoLongerCountsItOpen()
    {
        // Arrange
        await using var kit = await TicketKit.CreateAsync();
        var problem = (await kit.CreateAsync("Mail server down")).Ticket.ContentItemId;
        var incident = (await kit.CreateAsync("Can't send mail")).Ticket.ContentItemId;
        var survivor = (await kit.CreateAsync("Mail is stuck")).Ticket.ContentItemId;
        await LinkAsync(kit, incident, problem, TicketLinkKinds.Problem);

        // Act
        var merged = await kit.RunAsync(services => services.GetRequiredService<ITicketService>().MergeAsync(incident, survivor, cancellationToken: TestContext.Current.CancellationToken));

        // Assert
        Assert.True(merged.Succeeded, string.Join("; ", merged.Errors));
        Assert.Contains((await kit.GetAsync(incident)).GetOrCreate<TicketPart>().Links, link => link.Record == Ticket(problem) && link.Kind == TicketLinkKinds.Problem);
        Assert.Empty((await kit.GetAsync(survivor)).GetOrCreate<TicketPart>().Links);
        Assert.Equal([incident], await LinkingAsync(kit, problem, TicketLinkKinds.Problem));
        Assert.Empty(await OpenIncidentsAsync(kit, problem));
    }

    private static RecordRef Ticket(string id)
        => new(TicketsConstants.RecordKind, id);

    private static Task<TicketResult> LinkAsync(TicketKit kit, string ticketId, string otherId, string kind)
        => kit.RunAsync(services => services.GetRequiredService<ITicketService>().LinkAsync(ticketId, Ticket(otherId), kind, cancellationToken: TestContext.Current.CancellationToken));

    private static Task<IReadOnlyList<string>> OpenIncidentsAsync(TicketKit kit, string problemId)
        => kit.ReadAsync(services => TicketProblemObserver.OpenIncidentsAsync(services.GetRequiredService<TicketLinkReader>(), services.GetRequiredService<ISession>(), problemId, 100, TestContext.Current.CancellationToken));

    private static Task<List<string>> LinkingAsync(TicketKit kit, string ticketId, string kind)
        => kit.ReadAsync(async services => (await services.GetRequiredService<ISession>().QueryIndex<TicketLinkIndex>(index => index.LinkedTicketId == ticketId && index.Kind == kind).ListAsync(TestContext.Current.CancellationToken))
            .Select(index => index.TicketId)
            .Distinct(StringComparer.Ordinal)
            .ToList());
}
