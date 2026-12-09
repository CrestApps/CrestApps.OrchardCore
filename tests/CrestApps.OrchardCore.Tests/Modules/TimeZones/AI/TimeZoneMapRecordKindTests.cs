using CrestApps.OrchardCore.Tests.Doubles;
using System.Text.Json.Nodes;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.AI.Agent.RecordTools;
using CrestApps.OrchardCore.AI.Records;
using CrestApps.OrchardCore.Tests.Agent;
using CrestApps.OrchardCore.Tests.Agent.Records;
using CrestApps.OrchardCore.TimeZones;
using CrestApps.OrchardCore.TimeZones.Drivers;
using CrestApps.OrchardCore.TimeZones.Models;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Moq;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Tests.Modules.TimeZones.AI;

/// <summary>
/// The friendly time zone names are the writable <c>timeZoneMap</c> kind of the generic record tools, with
/// <c>ManageTimeZoneMaps</c>, and a save replays the map's own editor: the name is set when the map is created, and the
/// time zone can change later.
/// </summary>
public sealed class TimeZoneMapRecordKindTests
{
    [Fact]
    public void TheStartup_RegistersAWritableTimeZoneMapKind_WithManageTimeZoneMaps()
    {
        // Arrange
        var services = new ServiceCollection();

        new AIToolsStartup(new RecordTestLocalizer<AIToolsStartup>()).ConfigureServices(services);

        using var provider = services.BuildServiceProvider();

        // Act
        var kinds = provider.GetRequiredService<IOptions<AIRecordKindOptions>>().Value.Kinds;

        // Assert
        var kind = Assert.Single(kinds.Values);

        Assert.Equal(AIToolsStartup.TimeZoneMapKind, kind.Name);
        Assert.Equal(typeof(TimeZoneMap), kind.RecordType);
        Assert.True(kind.CanWrite);
        Assert.Equal(TimeZonesConstants.Permissions.ManageTimeZoneMaps.Name, kind.Permission.Name);
        Assert.False(string.IsNullOrWhiteSpace(kind.Description));
    }

    [Fact]
    public async Task SaveRecord_CreatesAMap_AndLaterChangesOnlyItsTimeZone()
    {
        // Arrange
        var maps = new InMemoryRecordManager<TimeZoneMap>();
        using var services = Build(maps);

        // Act
        var created = AgentToolTestContext.ReadJson(await AgentToolTestContext.InvokeAsync(new SaveRecordTool(RecordToolHarness.Kinds(services)), services, new()
        {
            ["kind"] = AIToolsStartup.TimeZoneMapKind,
            ["values"] = JsonNode.Parse("""{ "Name": "Mountain Time (Denver)", "TimeZoneId": "America/Denver" }"""),
        }));
        var id = created.GetProperty("id").GetString();
        var changed = AgentToolTestContext.ReadJson(await AgentToolTestContext.InvokeAsync(new SaveRecordTool(RecordToolHarness.Kinds(services)), services, new()
        {
            ["kind"] = AIToolsStartup.TimeZoneMapKind,
            ["id"] = id,
            ["values"] = JsonNode.Parse("""{ "TimeZoneId": "America/Phoenix" }"""),
        }));
        var stored = maps.Find(id);

        // Assert
        Assert.True(created.GetProperty("saved").GetBoolean());
        Assert.True(changed.GetProperty("saved").GetBoolean());
        Assert.Equal("Mountain Time (Denver)", stored.Name);
        Assert.Equal("America/Phoenix", stored.TimeZoneId);
        Assert.Equal("America/Phoenix", changed.GetProperty("record").GetProperty("timeZoneId").GetString());
    }

    [Fact]
    public async Task SaveRecord_RefusesACallerWithoutManageTimeZoneMaps_AndSavesNothing()
    {
        // Arrange
        var maps = new InMemoryRecordManager<TimeZoneMap>();
        using var services = Build(maps, (permission, _) => permission.Name != TimeZonesConstants.Permissions.ManageTimeZoneMaps.Name);

        // Act
        var result = await AgentToolTestContext.InvokeAsync(new SaveRecordTool(RecordToolHarness.Kinds(services)), services, new()
        {
            ["kind"] = AIToolsStartup.TimeZoneMapKind,
            ["values"] = JsonNode.Parse("""{ "Name": "Denver", "TimeZoneId": "America/Denver" }"""),
        });

        // Assert
        Assert.DoesNotContain("\"saved\":true", result, StringComparison.Ordinal);
        Assert.Empty(maps.Items);
    }

    private static ServiceProvider Build(InMemoryRecordManager<TimeZoneMap> maps, Func<global::OrchardCore.Security.Permissions.Permission, object, bool> authorize = null)
    {
        var services = AgentToolTestContext.CreateServices(signedIn: true, authorize);
        var clock = new Mock<IClock>();

        clock.Setup(value => value.GetTimeZones()).Returns(new[] { "UTC", "America/Denver", "America/Phoenix" }.Select(id => Mock.Of<ITimeZone>(zone => zone.TimeZoneId == id)).ToArray());

        services.AddLogging();
        services.AddLocalization();
        services.AddMvcCore().AddDataAnnotations();
        services.AddEditorDisplayManagement();
        services.AddSingleton(clock.Object);
        services.AddScoped<IDisplayDriver<TimeZoneMap>, TimeZoneMapDisplayDriver>();
        services.AddSingleton<INamedCatalogManager<TimeZoneMap>>(maps);
        services.AddScoped<AIRecordScopeChanges>();

        new AIToolsStartup(new RecordTestLocalizer<AIToolsStartup>()).ConfigureServices(services);

        return services.BuildServiceProvider();
    }
}
