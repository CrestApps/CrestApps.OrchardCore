using CrestApps.OrchardCore.Geo;
using CrestApps.OrchardCore.Geo.Core.Indexes;
using CrestApps.OrchardCore.Geo.Core.Services;
using CrestApps.OrchardCore.Geo.Models;
using CrestApps.OrchardCore.Geo.Services;
using CrestApps.OrchardCore.Tests.Calendars;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.DependencyInjection;
using Moq;

namespace CrestApps.OrchardCore.Tests.Geo;

/// <summary>
/// Pins what the territory editor and list moved into <see cref="TerritoryCommands"/>: the members of the kinds the page
/// lists are replaced while the others stay, and a deleted territory's children move up to its parent, on a real SQLite
/// store.
/// </summary>
public sealed class TerritoryCommandsTests
{
    /// <summary>
    /// The members of the listed kinds are replaced by the posted ones, without blanks or repeats, as primary members;
    /// members of kinds no module lists any more stay as they were.
    /// </summary>
    [Fact]
    public void MergeMembers_ReplacesTheListedKinds_AndKeepsTheOthers()
    {
        // Arrange
        TerritoryMember[] existing =
        [
            new() { Kind = "Staff", Id = "ada", Role = TerritoryRole.Secondary },
            new() { Kind = "Team", Id = "north", Role = TerritoryRole.Primary },
            new() { Kind = "Retired", Id = "old", Role = TerritoryRole.Secondary },
            new() { Kind = null, Id = "kindless" },
        ];
        var posted = new Dictionary<string, List<string>>
        {
            ["Staff"] = ["grace", "", null, "grace", "linus"],
            ["Unlisted"] = ["ignored"],
        };

        // Act
        var members = TerritoryCommands.MergeMembers(existing, ["Staff", "Team"], posted);

        // Assert
        Assert.Equal(
        [
            ("Retired", "old", TerritoryRole.Secondary),
            (null, "kindless", TerritoryRole.Primary),
            ("Staff", "grace", TerritoryRole.Primary),
            ("Staff", "linus", TerritoryRole.Primary),
        ], members.Select(member => (member.Kind, member.Id, member.Role)));
    }

    /// <summary>
    /// Without posted members, the listed kinds end with none.
    /// </summary>
    [Fact]
    public void MergeMembers_NothingPosted_EmptiesTheListedKinds()
    {
        // Arrange
        TerritoryMember[] existing = [new() { Kind = "Staff", Id = "ada" }, new() { Kind = "Retired", Id = "old" }];

        // Act
        var members = TerritoryCommands.MergeMembers(existing, ["Staff"], null);

        // Assert
        Assert.Equal(["old"], members.Select(member => member.Id));
    }

    /// <summary>
    /// Deleting a territory moves its children up to its own parent, then deletes it, and leaves every other territory
    /// alone.
    /// </summary>
    [Fact]
    public async Task DeleteAsync_MovesTheChildrenUp_AndDeletesOnlyTheTerritory()
    {
        // Arrange
        await using var harness = await CreateAsync();
        var ids = await harness.RunAsync(async services =>
        {
            var manager = services.GetRequiredService<ServiceTerritoryManager>();
            var region = await CreateTerritoryAsync(manager, "Region", null, "01*");
            var district = await CreateTerritoryAsync(manager, "District", region, "02*");
            var east = await CreateTerritoryAsync(manager, "East", district, "03*");
            var west = await CreateTerritoryAsync(manager, "West", district, "04*");
            var other = await CreateTerritoryAsync(manager, "Other", region, "05*");

            return (Region: region, District: district, East: east, West: west, Other: other);
        });

        // Act
        var moved = await harness.RunAsync(async services =>
        {
            var manager = services.GetRequiredService<ServiceTerritoryManager>();

            return await TerritoryCommands.DeleteAsync(manager, await manager.FindByIdAsync(ids.District), TestContext.Current.CancellationToken);
        });

        // Assert
        var left = await harness.RunAsync(
            async services => (await services.GetRequiredService<ServiceTerritoryManager>().GetAllAsync(TestContext.Current.CancellationToken)).ToDictionary(territory => territory.ItemId),
            commit: false);

        Assert.Equal(new[] { ids.East, ids.West }.Order(StringComparer.Ordinal), moved.Select(territory => territory.ItemId).Order(StringComparer.Ordinal));
        Assert.False(left.ContainsKey(ids.District));
        Assert.Equal(4, left.Count);
        Assert.Equal(ids.Region, left[ids.East].ParentId);
        Assert.Equal(ids.Region, left[ids.West].ParentId);
        Assert.Equal(ids.Region, left[ids.Other].ParentId);
        Assert.Null(left[ids.Region].ParentId);
    }

    private static async Task<string> CreateTerritoryAsync(ServiceTerritoryManager manager, string name, string parentId, string postalCode)
    {
        var territory = await manager.NewAsync();

        territory.Name = name;
        territory.ParentId = parentId;
        territory.PostalCodes = [postalCode];
        await manager.CreateAsync(territory);

        return territory.ItemId;
    }

    private static Task<CalendarTestHarness> CreateAsync()
    {
        return CalendarTestHarness.CreateAsync(
            services =>
            {
                services.AddSingleton(new Mock<IGeoSettingsService>().Object);
                services.AddSingleton<IDistributedCache>(new MemoryDistributedCache(Microsoft.Extensions.Options.Options.Create(new MemoryDistributedCacheOptions())));
                services.AddGeoCore();
            },
            GeoIndexSchema.CreateAsync,
            [new ServiceTerritoryIndexProvider(), new GeocodeRequestIndexProvider()],
            [GeoConstants.CollectionName]);
    }
}
