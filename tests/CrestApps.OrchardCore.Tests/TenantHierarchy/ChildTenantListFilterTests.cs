using CrestApps.OrchardCore.TenantHierarchy.Models;
using CrestApps.OrchardCore.TenantHierarchy.Services;
using CrestApps.OrchardCore.TenantHierarchy.ViewModels;

namespace CrestApps.OrchardCore.Tests.TenantHierarchy;

/// <summary>
/// The search, state filter and sort of the child tenants list, which moved from <c>ChildTenantsController</c> into
/// <see cref="ChildTenantListFilter"/>. These pin what the list did before the move: the search matches the name, host
/// or description in any case; each state filter shows the same sites; and the list is sorted by name, newest or state.
/// </summary>
public sealed class ChildTenantListFilterTests
{
    private static readonly ChildTenantInfo[] _tenants =
    [
        Tenant("Contoso", "contoso.example.com", "Retail shop", ChildTenantStatus.Ready, ChildTenantRuntimeState.Running, 3),
        Tenant("Adatum", "adatum.example.com", null, ChildTenantStatus.Ready, ChildTenantRuntimeState.Suspended, 1),
        Tenant("Bellows", "bellows.example.com", "New site", ChildTenantStatus.Provisioning, ChildTenantRuntimeState.Uninitialized, 5),
        Tenant("Fabrikam", null, "Wholesale", ChildTenantStatus.Ready, ChildTenantRuntimeState.Initializing, 2),
        Tenant("Erie", "erie.example.com", null, ChildTenantStatus.Failed, ChildTenantRuntimeState.Uninitialized, 4),
        Tenant("Dover", "dover.example.com", null, ChildTenantStatus.Removing, ChildTenantRuntimeState.Suspended, 6),
        Tenant("Gale", "gale.example.com", null, ChildTenantStatus.PendingRemoval, ChildTenantRuntimeState.Running, 7),
        Tenant("Harbor", "harbor.example.com", null, ChildTenantStatus.Ready, ChildTenantRuntimeState.ChangedByPlatform, 8),
    ];

    /// <summary>
    /// The search matches the name, the host or the description, ignoring case and surrounding spaces.
    /// </summary>
    [Theory]
    [InlineData("  contoso ", new[] { "Contoso" })]
    [InlineData("ADATUM.EXAMPLE", new[] { "Adatum" })]
    [InlineData("wholesale", new[] { "Fabrikam" })]
    [InlineData("nothing like it", new string[0])]
    public void Apply_SearchesTheNameHostAndDescription(string search, string[] expected)
    {
        // Act
        var names = Names(new ChildTenantListOptions { Search = search });

        // Assert
        Assert.Equal(expected, names);
    }

    /// <summary>
    /// Each state filter shows the sites it did before; sites are sorted by name.
    /// </summary>
    [Theory]
    [InlineData(ChildTenantStateFilter.Running, new[] { "Contoso" })]
    [InlineData(ChildTenantStateFilter.Suspended, new[] { "Adatum" })]
    [InlineData(ChildTenantStateFilter.SettingUp, new[] { "Bellows", "Fabrikam" })]
    [InlineData(ChildTenantStateFilter.Failed, new[] { "Erie" })]
    [InlineData(ChildTenantStateFilter.PendingRemoval, new[] { "Dover", "Gale" })]
    [InlineData(ChildTenantStateFilter.ChangedByPlatform, new[] { "Harbor" })]
    public void Apply_FiltersByState(ChildTenantStateFilter state, string[] expected)
    {
        // Act
        var names = Names(new ChildTenantListOptions { State = state });

        // Assert
        Assert.Equal(expected, names);
    }

    /// <summary>
    /// Every site shows with no filter, by name; newest first; or by state, then name.
    /// </summary>
    [Fact]
    public void Apply_SortsByNameNewestOrState()
    {
        // Act
        var byName = Names(new ChildTenantListOptions());
        var newest = Names(new ChildTenantListOptions { OrderBy = ChildTenantSort.Newest });
        var byState = Names(new ChildTenantListOptions { OrderBy = ChildTenantSort.State });

        // Assert
        Assert.Equal(["Adatum", "Bellows", "Contoso", "Dover", "Erie", "Fabrikam", "Gale", "Harbor"], byName);
        Assert.Equal(["Harbor", "Gale", "Dover", "Bellows", "Erie", "Contoso", "Fabrikam", "Adatum"], newest);
        Assert.Equal(["Contoso", "Gale", "Adatum", "Dover", "Bellows", "Erie", "Fabrikam", "Harbor"], byState);
    }

    private static string[] Names(ChildTenantListOptions options)
        => [.. ChildTenantListFilter.Apply(_tenants, options).Select(tenant => tenant.Entry.DisplayName)];

    private static ChildTenantInfo Tenant(string name, string host, string description, ChildTenantStatus status, ChildTenantRuntimeState state, int day)
        => new()
        {
            Entry = new ChildTenantEntry
            {
                DisplayName = name,
                Host = host,
                Description = description,
                Status = status,
                CreatedUtc = new DateTime(2026, 11, day, 0, 0, 0, DateTimeKind.Utc),
            },
            State = state,
        };
}
