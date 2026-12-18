using System.Text.Json;
using CrestApps.OrchardCore.Geo.AI;
using CrestApps.OrchardCore.Tests.Agent;
using CrestApps.OrchardCore.Tests.AI.Access;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Tests.Geo.AI;

/// <summary>
/// Who may call <c>findServiceTerritory</c>: whoever manages the territories, and to look up a street address also whoever
/// manages the settings of the maps provider.
/// </summary>
public sealed class GeoToolAccessTests
{
    private const string ManageTerritories = "ManageGeoTerritories";
    private const string ManageSettings = "ManageGeoSettings";

    [Theory]
    [InlineData("postalCode", "\"78745\"", ManageTerritories, true)]
    [InlineData("postalCode", "\"78745\"", ManageSettings, false)]
    [InlineData("text", "\"500 Main St, Austin\"", ManageTerritories, false)]
    [InlineData("text", "\"500 Main St, Austin\"", "ManageGeoTerritories,ManageGeoSettings", true)]
    [InlineData("text", "\" \"", ManageTerritories, true)]
    [InlineData("address", "{\"city\":\"Austin\"}", ManageTerritories, false)]
    [InlineData("address", "{\"city\":\"Austin\"}", "ManageGeoTerritories,ManageGeoSettings", true)]
    [InlineData("address", "null", ManageTerritories, true)]
    public async Task FindingATerritory_NeedsThePermissionOfTheMapsSettings_OnlyToLookUpAnAddress(string argument, string json, string held, bool expected)
    {
        // Arrange
        await using var services = AgentToolTestContext
            .CreateServices(authorize: (permission, _) => held.Split(',').Contains(permission.Name, StringComparer.Ordinal))
            .BuildServiceProvider();

        // Act
        var decision = await AIToolAccessTestServices.DecideAsync(FindServiceTerritoryTool.TheName, services, new() { [argument] = JsonElement.Parse(json) });

        // Assert
        Assert.Equal(expected, decision.IsAllowed);
    }
}
