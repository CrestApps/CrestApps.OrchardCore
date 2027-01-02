using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.Testing;
using CrestApps.OrchardCore.Tickets;
using CrestApps.OrchardCore.Tickets.Core.Services;
using CrestApps.OrchardCore.Tickets.Models;
using CrestApps.OrchardCore.Tickets.Services;
using CrestApps.OrchardCore.YesSql.Core.Upgrades;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Documents;
using YesSql;

namespace CrestApps.OrchardCore.ProfessionalServices.IntegrationTests;

/// <summary>
/// Ticket links on the shared record links, on a real tenant: the step copies the links tickets made before
/// record links existed, each once however often it runs, and its report counts the same links on both sides; then the
/// tickets read the record links, and a new link is written to both.
/// </summary>
[Collection(ProfessionalServicesCollection.Name)]
public sealed class TicketRecordLinksTests
{
    private readonly ProfessionalServicesTestHost _host;

    public TicketRecordLinksTests(ProfessionalServicesTestHost host)
    {
        _host = host;
    }

    [Fact]
    public async Task TicketLinkStep_RunTwice_CopiesEachOnce_ReportMatches()
    {
        // Arrange: tickets linked as a problem and incidents, related both ways, and to a record of another kind.
        var tenant = await _host.CreateTenantAsync(TicketsConstants.Features.Tickets);
        var problem = await CreateTicketAsync(tenant, "Mail server down");
        var firstIncident = await CreateTicketAsync(tenant, "Can't send mail");
        var secondIncident = await CreateTicketAsync(tenant, "Mail bounces");
        var related = await CreateTicketAsync(tenant, "Calendar slow");
        var order = new RecordRef("Order", "o-1001");

        await LinkAsync(tenant, firstIncident, Ticket(problem), TicketLinkKinds.Problem);
        await LinkAsync(tenant, secondIncident, Ticket(problem), TicketLinkKinds.Problem);
        await LinkAsync(tenant, related, Ticket(problem), TicketLinkKinds.Related);
        await LinkAsync(tenant, problem, Ticket(related), TicketLinkKinds.Related);
        await LinkAsync(tenant, secondIncident, order, TicketLinkKinds.Related);

        // The links were made before record links existed: only the tickets hold them.
        await _host.InTenantAsync(tenant, async services =>
        {
            var store = services.GetRequiredService<IRecordLinkStore>();

            foreach (var link in await store.ListPageAsync(0, 100, TestContext.Current.CancellationToken))
            {
                await store.RemoveAsync(link, TestContext.Current.CancellationToken);
            }
        });

        // Act
        await RunStepAsync(tenant);
        var afterFirstRun = await RecordLinksAsync(tenant);
        await RunStepAsync(tenant);
        var afterSecondRun = await RecordLinksAsync(tenant);
        var report = await _host.InTenantAsync(tenant, services => services.GetRequiredService<IDocumentManager<TicketRecordLinksDocument>>().GetOrCreateImmutableAsync());
        var reads = await _host.InTenantAsync(tenant, async services =>
        {
            var reader = new TicketLinkReader(
                services.GetRequiredService<ISession>(),
                links: services.GetService<IRecordLinkStore>(),
                documents: services.GetService<IDocumentManager<TicketRecordLinksDocument>>(),
                linkOptions: services.GetService<Microsoft.Extensions.Options.IOptions<RecordLinkOptions>>());

            return (
                RecordLinks: await reader.ReadsRecordLinksAsync(),
                Incidents: await reader.LinkingTicketIdsAsync(problem, TicketLinkKinds.Problem, TestContext.Current.CancellationToken),
                Problems: await reader.LinkedTicketIdsAsync(TicketLinkKinds.Problem, TestContext.Current.CancellationToken));
        });

        // Assert: one record link per pair and kind, the related pair once although both tickets hold it.
        Assert.Equal(4, afterFirstRun.Count);
        Assert.Equal(afterFirstRun.Select(link => link.ItemId).Order(StringComparer.Ordinal), afterSecondRun.Select(link => link.ItemId).Order(StringComparer.Ordinal));
        Assert.True(report.Verified);
        Assert.NotNull(report.VerifiedUtc);
        Assert.Equal(2, report.TicketLinks[TicketLinkKinds.Problem]);
        Assert.Equal(3, report.TicketLinks[TicketLinkKinds.Related]);
        Assert.Equal(report.TicketLinks.OrderBy(pair => pair.Key, StringComparer.Ordinal), report.RecordLinks.OrderBy(pair => pair.Key, StringComparer.Ordinal));
        Assert.True(reads.RecordLinks);
        Assert.Equal(new[] { firstIncident, secondIncident }.Order(StringComparer.Ordinal), reads.Incidents.Order(StringComparer.Ordinal));
        Assert.Equal([problem], reads.Problems);

        // A new link goes to both, and its removal from both.
        var thirdIncident = await CreateTicketAsync(tenant, "Mail is slow");
        await LinkAsync(tenant, thirdIncident, Ticket(problem), TicketLinkKinds.Problem);
        var withNew = await IncidentsAsync(tenant, problem);
        await LinkAsync(tenant, thirdIncident, Ticket(problem), kind: null);
        var withoutNew = await IncidentsAsync(tenant, problem);

        Assert.Contains(thirdIncident, withNew);
        Assert.DoesNotContain(thirdIncident, withoutNew);
        Assert.Equal(4, (await RecordLinksAsync(tenant)).Count);
    }

    private static RecordRef Ticket(string id)
        => new(TicketsConstants.RecordKind, id);

    // Runs the step to its end, a batch per scope as the background task does, keeping its cursor between batches.
    private async Task RunStepAsync(TestTenant tenant)
    {
        var context = new ResumableStepContext();

        context.Data["after"] = "0";

        for (var batch = 0; batch < 100; batch++)
        {
            var done = await _host.InTenantAsync(tenant, services => services.GetServices<IResumableStep>()
                .Single(step => step.Name == TicketRecordLinksStep.StepName)
                .RunAsync(context, TestContext.Current.CancellationToken));

            if (done)
            {
                return;
            }
        }

        Assert.Fail("The ticket links step didn't finish.");
    }

    private Task<IReadOnlyList<RecordLink>> RecordLinksAsync(TestTenant tenant)
        => _host.InTenantAsync(tenant, services => services.GetRequiredService<IRecordLinkStore>().ListPageAsync(0, 100, TestContext.Current.CancellationToken));

    private Task<IReadOnlyList<string>> IncidentsAsync(TestTenant tenant, string problemId)
        => _host.InTenantAsync(tenant, services => new TicketLinkReader(
            services.GetRequiredService<ISession>(),
            links: services.GetService<IRecordLinkStore>(),
            documents: services.GetService<IDocumentManager<TicketRecordLinksDocument>>(),
            linkOptions: services.GetService<Microsoft.Extensions.Options.IOptions<RecordLinkOptions>>()).LinkingTicketIdsAsync(problemId, TicketLinkKinds.Problem, TestContext.Current.CancellationToken));

    private Task LinkAsync(TestTenant tenant, string ticketId, RecordRef record, string kind)
        => _host.InTenantAsync(tenant, async services =>
        {
            var result = await services.GetRequiredService<ITicketService>().LinkAsync(ticketId, record, kind, cancellationToken: TestContext.Current.CancellationToken);

            Assert.True(result.Succeeded, string.Join("; ", result.Errors));
        });

    private Task<string> CreateTicketAsync(TestTenant tenant, string subject)
        => _host.InTenantAsync(tenant, async services =>
        {
            var result = await services.GetRequiredService<ITicketService>().CreateAsync(new TicketCreateRequest
            {
                Subject = subject,
                Body = "Opened by the professional services integration tests.",
            }, TestContext.Current.CancellationToken);

            Assert.True(result.Succeeded, string.Join("; ", result.Errors));

            return result.Ticket.ContentItemId;
        });
}
