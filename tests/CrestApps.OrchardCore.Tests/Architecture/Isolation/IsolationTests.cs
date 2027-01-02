using CrestApps.OrchardCore.Tests.Calendars;
using CrestApps.OrchardCore.Tests.Doubles;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Tests.Architecture.Isolation;

/// <summary>
/// No user sees another account's records through any probed way in. Staff scoped to account A's desk, and A's portal
/// user, see only A's records; the same for B.
/// </summary>
public sealed class IsolationTests
{
    public static TheoryData<string> Probes()
        => [.. IsolationProbes.All().Select(probe => probe.Name)];

    [Theory]
    [MemberData(nameof(Probes))]
    public async Task NoUser_SeesAnotherAccountsRecords(string probeName)
    {
        // Arrange
        await using var world = await IsolationWorld.CreateAsync();
        var probe = IsolationProbes.All().Single(candidate => candidate.Name == probeName);

        // Act & Assert
        await world.AssertNoForeignRecordsAsync(probe);
    }

    public static TheoryData<string> PermissionScopedProbes()
        => [.. ProfessionalServicesDataSetProbes.PermissionScoped().Select(probe => probe.Name)];

    /// <summary>
    /// A data set that a tenant-wide permission opens (WP15-T01): no user without the permission reads a row, whichever
    /// account they belong to, and a holder of the permission reads the rows of both accounts.
    /// </summary>
    [Theory]
    [MemberData(nameof(PermissionScopedProbes))]
    public async Task PermissionScopedDataSet_ShowsNothingWithoutItsPermission(string probeName)
    {
        // Arrange
        await using var world = await IsolationWorld.CreateAsync();
        var probe = ProfessionalServicesDataSetProbes.PermissionScoped().Single(candidate => candidate.Name == probeName);
        var holder = CalendarTestHarness.User("finance", [.. probe.Permissions.Select(permission => permission.Name)]);
        var leaks = new List<string>();

        // Act
        foreach (var user in world.Users)
        {
            var holds = probe.Permissions.All(permission => Holds(user.Principal, permission));
            var ids = await world.Harness.RunAsync(services => probe.ListAsync(world, user.Principal, services), commit: false);

            if (!holds && ids.Count > 0)
            {
                leaks.Add($"{user.UserId} saw {string.Join(", ", ids)} without the permission");
            }
        }

        var seen = await world.Harness.RunAsync(services => probe.ListAsync(world, holder, services), commit: false);

        // Assert
        Assert.True(leaks.Count == 0, $"The probe {probe.Name} leaked: {string.Join("; ", leaks)}");
        Assert.Contains(seen, id => world.SideOf(id) == IsolationWorld.SideA);
        Assert.Contains(seen, id => world.SideOf(id) == IsolationWorld.SideB);
        Assert.All(seen, id => Assert.NotNull(world.SideOf(id)));
    }

    [Fact]
    public async Task EachSide_SeesItsOwnRecords()
    {
        // Arrange
        await using var world = await IsolationWorld.CreateAsync();

        // Act
        var staffA = await ListAsync(world, new IsolationProbes.StaffTicketListProbe(), "staff-a");
        var mineA = await ListAsync(world, new IsolationProbes.PortalTicketListProbe(organization: false), "portal-a");
        var organizationA = await ListAsync(world, new IsolationProbes.PortalTicketListProbe(organization: true), "portal-a");
        var invoicesB = await ListAsync(world, new IsolationProbes.MyInvoicesProbe(), "portal-b");
        var agreementsB = await ListAsync(world, new IsolationProbes.AccountAgreementsTabProbe(), "staff-b");
        var portalAgreementsA = await ListAsync(world, new IsolationProbes.PortalAgreementsProbe(), "portal-a");
        var portalProjectsB = await ListAsync(world, new IsolationProbes.PortalProjectsProbe(), "portal-b");

        // Assert
        Assert.Equal(["ticket-a1", "ticket-a2", "ticket-a3"], staffA.Order(StringComparer.Ordinal));
        Assert.Equal(["ticket-a1", "ticket-a2"], mineA.Order(StringComparer.Ordinal));
        Assert.Equal(["ticket-a1", "ticket-a2", "ticket-a3"], organizationA.Order(StringComparer.Ordinal));
        Assert.Equal(["invoice-b1"], invoicesB);
        Assert.Equal(["agreement-b1", "agreement-b2"], agreementsB.Order(StringComparer.Ordinal));
        Assert.Equal(["agreement-a1"], portalAgreementsA);
        Assert.Equal(["project-b1", "project-b2"], portalProjectsB.Order(StringComparer.Ordinal));
    }

    /// <summary>
    /// A data set limited to the accounts its reader may see never groups in the database, whose
    /// grouping statement reads the whole index: it leaves the grouping to the engine, which reads only the reader's rows.
    /// </summary>
    [Fact]
    public async Task AccountScopedDataSet_DoesNotCountAnotherAccountsRecordsInTheDatabase()
    {
        // Arrange
        await using var world = await IsolationWorld.CreateAsync();
        var staffA = world.Users.Single(user => user.UserId == "staff-a").Principal;

        // Act
        var (agreements, invoices) = await world.Harness.RunAsync(async services =>
        {
            var session = services.GetRequiredService<global::YesSql.ISession>();
            var authorization = services.GetRequiredService<Microsoft.AspNetCore.Authorization.IAuthorizationService>();
            var agreementSet = new global::CrestApps.OrchardCore.Agreements.Reports.AgreementRegisterDataSet(session, authorization, IsolationProbes.AgreementAccess(services), RecipeRoundTrip.Localizer<global::CrestApps.OrchardCore.Agreements.Reports.AgreementRegisterDataSet>());
            var invoiceSet = new global::CrestApps.OrchardCore.Invoicing.Reports.InvoicesReportDataSet(session, authorization, IsolationProbes.InvoiceAccess(services), RecipeRoundTrip.Localizer<global::CrestApps.OrchardCore.Invoicing.Reports.InvoicesReportDataSet>());

            return (
                await ((global::OrchardCore.DataSources.IAggregateRecordDataSet)agreementSet).AggregateAsync(Count(agreementSet.Descriptor.Name, staffA), TestContext.Current.CancellationToken),
                await ((global::OrchardCore.DataSources.IAggregateRecordDataSet)invoiceSet).AggregateAsync(Count(invoiceSet.Descriptor.Name, staffA), TestContext.Current.CancellationToken));
        }, commit: false);

        // Assert
        Assert.Null(agreements);
        Assert.Null(invoices);
    }

    private static global::OrchardCore.DataSources.DataAggregateQuery Count(string dataSet, System.Security.Claims.ClaimsPrincipal user)
        => new()
        {
            DataSet = dataSet,
            Measures = [new global::OrchardCore.DataSources.DataAggregateMeasure { Function = global::OrchardCore.DataSources.DataAggregate.Count }],
            Context = new global::OrchardCore.DataSources.DataSourceContext { User = user },
        };

    private static bool Holds(System.Security.Claims.ClaimsPrincipal user, global::OrchardCore.Security.Permissions.Permission permission)
        => user.HasClaim(global::OrchardCore.Security.Permissions.Permission.ClaimType, permission.Name)
            || permission.ImpliedBy?.Any(implied => implied is not null && Holds(user, implied)) == true;

    private static Task<IReadOnlyList<string>> ListAsync(IsolationWorld world, IIsolationProbe probe, string userId)
        => world.Harness.RunAsync(services => probe.ListAsync(world, world.Users.Single(user => user.UserId == userId), services), commit: false);
}
