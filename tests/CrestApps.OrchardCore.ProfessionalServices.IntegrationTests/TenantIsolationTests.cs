using CrestApps.Core.Services;
using CrestApps.OrchardCore.Testing;
using CrestApps.OrchardCore.Tickets;
using CrestApps.OrchardCore.Tickets.Models;
using CrestApps.OrchardCore.Tickets.Services;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.ContentManagement;

namespace CrestApps.OrchardCore.ProfessionalServices.IntegrationTests;

/// <summary>
/// The two-tenant variant of the isolation harness: a record created in one tenant is never read from
/// another, whatever the database. On SQL Server both tenants share one database and differ only by table prefix, which
/// is where a leak would show.
/// </summary>
[Collection(ProfessionalServicesCollection.Name)]
public sealed class TenantIsolationTests
{
    private readonly ProfessionalServicesTestHost _host;

    public TenantIsolationTests(ProfessionalServicesTestHost host)
    {
        _host = host;
    }

    [Fact]
    public async Task TwoTenants_DoNotSeeEachOthersRecords()
    {
        // Arrange
        var tenantA = await _host.CreateTenantAsync(TicketsConstants.Features.Tickets);
        var tenantB = await _host.CreateTenantAsync(TicketsConstants.Features.Tickets);
        var ticketOfA = await CreateTicketAsync(tenantA, "Printer jams on floor 2");
        var ticketOfB = await CreateTicketAsync(tenantB, "VPN drops every hour");

        // Act
        var listedInB = await ListTicketIdsAsync(tenantB);
        var listedInA = await ListTicketIdsAsync(tenantA);
        var foundInB = await _host.InTenantAsync(tenantB, services => services.GetRequiredService<IContentManager>().GetAsync(ticketOfA, VersionOptions.Latest));

        // Assert
        Assert.Contains(ticketOfB, listedInB);
        Assert.DoesNotContain(ticketOfA, listedInB);
        Assert.Contains(ticketOfA, listedInA);
        Assert.DoesNotContain(ticketOfB, listedInA);
        Assert.Null(foundInB);
    }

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

    // Lists every ticket of every desk of the tenant, as a user who may see all of them would.
    private Task<List<string>> ListTicketIdsAsync(TestTenant tenant)
        => _host.InTenantAsync(tenant, async services =>
        {
            var desks = await services.GetRequiredService<ICatalog<TicketDesk>>().GetAllAsync(TestContext.Current.CancellationToken);
            var (tickets, _) = await services.GetRequiredService<ITicketService>().ListAsync(new TicketScopedQuery
            {
                Query = new TicketQuery(),
                AllDeskIds = [.. desks.Select(desk => desk.ItemId)],
            }, TestContext.Current.CancellationToken);

            return tickets.Select(ticket => ticket.ContentItemId).ToList();
        });
}
