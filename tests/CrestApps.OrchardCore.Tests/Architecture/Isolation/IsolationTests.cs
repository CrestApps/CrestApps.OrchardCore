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

    private static Task<IReadOnlyList<string>> ListAsync(IsolationWorld world, IIsolationProbe probe, string userId)
        => world.Harness.RunAsync(services => probe.ListAsync(world, world.Users.Single(user => user.UserId == userId), services), commit: false);
}
