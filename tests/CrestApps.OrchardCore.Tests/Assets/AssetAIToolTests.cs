using System.Security.Claims;
using System.Text.Json;
using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.AI.Records;
using CrestApps.OrchardCore.Assets;
using CrestApps.OrchardCore.Assets.AI;
using CrestApps.OrchardCore.Assets.Core.Services;
using CrestApps.OrchardCore.Assets.Models;
using CrestApps.OrchardCore.Assets.Services;
using CrestApps.OrchardCore.Tests.Calendars;
using CrestApps.OrchardCore.Tests.Telephony.Doubles;
using CrestApps.OrchardCore.Tests.Workforce;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using OrchardCore.Modules;
using Asset = CrestApps.OrchardCore.Assets.Models.Asset;

namespace CrestApps.OrchardCore.Tests.Assets;

/// <summary>
/// The asset AI tools: they refuse a caller who is not signed in or lacks the Assets permission, list, read, save and
/// delete assets and asset types as the Assets pages do, and record meter readings through the asset service. Asset types
/// are a record kind the record tools only read; saveAssetType and deleteAssetType write them.
/// </summary>
public sealed class AssetAIToolTests
{
    internal static readonly string[] NewTools =
    [
        ListAssetsTool.ToolName,
        GetAssetTool.ToolName,
        RecordAssetMeterReadingTool.ToolName,
        SaveAssetTool.ToolName,
        DeleteAssetTool.ToolName,
        SaveAssetTypeTool.ToolName,
        DeleteAssetTypeTool.ToolName,
    ];

    private static readonly string[] _manageTools = [RecordAssetMeterReadingTool.ToolName, SaveAssetTool.ToolName, DeleteAssetTool.ToolName, SaveAssetTypeTool.ToolName, DeleteAssetTypeTool.ToolName];

    private static readonly string[] _destructiveTools = [DeleteAssetTool.ToolName, DeleteAssetTypeTool.ToolName];

    public static TheoryData<string> ToolNames
    {
        get
        {
            var data = new TheoryData<string>();

            foreach (var name in NewTools)
            {
                data.Add(name);
            }

            return data;
        }
    }

    [Theory]
    [MemberData(nameof(ToolNames))]
    public async Task Tool_RefusesACallerWhoIsNotSignedIn(string toolName)
    {
        await using var harness = await CreateAsync();

        var result = await InvokeAsync(harness, toolName, new ClaimsPrincipal(new ClaimsIdentity()), new() { ["asset"] = "x" });

        Assert.Equal(AssetToolBase.SignInRequired, result);
    }

    [Theory]
    [MemberData(nameof(ToolNames))]
    public async Task Tool_RefusesACallerWithoutThePermission(string toolName)
    {
        await using var harness = await CreateAsync();

        var result = await InvokeAsync(harness, toolName, CalendarTestHarness.User("ana", "SomethingElse"), new() { ["asset"] = "x" });

        Assert.StartsWith("The user isn't allowed to do this", result, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(RecordAssetMeterReadingTool.ToolName)]
    [InlineData(SaveAssetTool.ToolName)]
    [InlineData(DeleteAssetTool.ToolName)]
    [InlineData(SaveAssetTypeTool.ToolName)]
    [InlineData(DeleteAssetTypeTool.ToolName)]
    public async Task ToolsThatChangeAssets_NeedManageAssets_AndChangeNothing(string toolName)
    {
        // Arrange
        await using var harness = await CreateAsync();
        var type = await AssetsTests.AddTypeAsync(harness);
        var boiler = await AddAssetAsync(harness, type, "Boiler");

        // Act
        var result = await InvokeAsync(harness, toolName, Viewer(), new() { ["asset"] = boiler.ItemId, ["id"] = type.ItemId, ["name"] = "Changed", ["meter"] = "Hours run", ["value"] = 1 });
        var stored = await FindAssetAsync(harness, boiler.ItemId);
        var storedType = await harness.RunAsync(services => services.GetRequiredService<AssetTypeManager>().FindByIdAsync(type.ItemId).AsTask(), commit: false);

        // Assert
        Assert.Equal(AssetToolBase.NotAllowed(AssetsPermissions.ManageAssets), result);
        Assert.Equal("Boiler", stored.Name);
        Assert.Equal("Equipment", storedType.Name);
    }

    [Fact]
    public async Task GetAsset_WithHistory_ListsTheReadingsNewestFirst_AndFiltersByMeter()
    {
        // Arrange
        await using var harness = await CreateAsync();
        var type = await AssetsTests.AddTypeAsync(harness);
        var boiler = await AddAssetAsync(harness, type, "Boiler");

        await harness.RunAsync(async services =>
        {
            var service = services.GetRequiredService<AssetService>();

            await service.RecordReadingAsync(new AssetMeterReading { AssetId = boiler.ItemId, Meter = "Hours run", Value = 10, Utc = CalendarTestHarness.Now.AddHours(-3) });
            await service.RecordReadingAsync(new AssetMeterReading { AssetId = boiler.ItemId, Meter = "Pressure", Value = 1.5m, Utc = CalendarTestHarness.Now.AddHours(-2) });
            await service.RecordReadingAsync(new AssetMeterReading { AssetId = boiler.ItemId, Meter = "Hours run", Value = 12, Utc = CalendarTestHarness.Now.AddHours(-1) });
        });

        // Act
        var plain = JsonElement.Parse(await InvokeAsync(harness, GetAssetTool.ToolName, Viewer(), new() { ["asset"] = boiler.ItemId }));
        var history = JsonElement.Parse(await InvokeAsync(harness, GetAssetTool.ToolName, Viewer(), new() { ["asset"] = boiler.ItemId, ["history"] = true }));
        var hours = JsonElement.Parse(await InvokeAsync(harness, GetAssetTool.ToolName, Viewer(), new() { ["asset"] = boiler.ItemId, ["history"] = true, ["meter"] = "hours run" }));

        // Assert
        Assert.Equal(JsonValueKind.Null, plain.GetProperty("readings").ValueKind);
        Assert.Equal(2, plain.GetProperty("latestReadings").GetArrayLength());
        Assert.Equal([12m, 1.5m, 10m], history.GetProperty("readings").EnumerateArray().Select(reading => reading.GetProperty("value").GetDecimal()));
        Assert.Equal([12m, 10m], hours.GetProperty("readings").EnumerateArray().Select(reading => reading.GetProperty("value").GetDecimal()));
    }

    [Fact]
    public async Task SaveAsset_CreatesAnAssetAsTheEditorDoes_WithItsAttributesOwnerAndWarranty()
    {
        // Arrange
        await using var harness = await CreateAsync(services => services.AddScoped<global::CrestApps.OrchardCore.Parties.Services.IPartySource>(_ => new FakeOwnerSource(AssetOwnerKind.Contact, ("c1", "Dana Reyes"))));
        var type = await AddTypeWithAttributesAsync(harness);

        // Act
        var result = JsonElement.Parse(await InvokeAsync(harness, SaveAssetTool.ToolName, Manager(), new()
        {
            ["type"] = "furnace",
            ["name"] = "Basement furnace",
            ["serialNumber"] = "SN-42",
            ["ownerKind"] = "Contact",
            ["ownerId"] = "c1",
            ["installDate"] = "2024-03-01",
            ["location"] = new { addressLine1 = "1 Main St", city = "Boston", postalCode = "02110", country = "us" },
            ["warranty"] = new { start = "2024-03-01", end = "2029-02-28", provider = "Carrier" },
            ["attributes"] = new Dictionary<string, object> { ["BTU"] = "80000", ["Gas"] = true, ["Serviced on"] = "2025-11-01" },
            ["documents"] = new[] { "assets/furnace-manual.pdf" },
        }));
        var stored = await FindAssetAsync(harness, result.GetProperty("id").GetString());

        // Assert
        Assert.True(result.GetProperty("created").GetBoolean());
        Assert.StartsWith("A-", stored.Number, StringComparison.Ordinal);
        Assert.Equal("Basement furnace", stored.Name);
        Assert.Equal(type.ItemId, stored.AssetTypeId);
        Assert.Equal(AssetOwnerKind.Contact, stored.OwnerKind);
        Assert.Equal("c1", stored.OwnerId);
        Assert.Equal(new DateOnly(2024, 3, 1), stored.InstallDate);
        Assert.Equal("US", stored.Location.Country);
        Assert.Equal(new DateOnly(2029, 2, 28), stored.Warranty.EndDate);
        Assert.Equal("Carrier", stored.Warranty.Provider);
        Assert.Equal("80000", stored.Attributes["BTU"]);
        Assert.Equal("Yes", stored.Attributes["Gas"]);
        Assert.Equal("2025-11-01", stored.Attributes["Serviced on"]);
        Assert.Equal(["assets/furnace-manual.pdf"], stored.Documents);
        Assert.Null(stored.Fleet);
    }

    [Fact]
    public async Task SaveAsset_ChangesOnlyTheFieldsGiven_AndRefusesWhatTheEditorWouldNotTake()
    {
        // Arrange
        await using var harness = await CreateAsync();
        var type = await AddTypeWithAttributesAsync(harness);
        var boiler = await AddAssetAsync(harness, type, "Boiler", asset =>
        {
            asset.SerialNumber = "SN-1";
            asset.Attributes["BTU"] = "60000";
            asset.Warranty = new AssetWarranty { StartDate = new DateOnly(2024, 1, 1), EndDate = new DateOnly(2026, 1, 1), Provider = "Old provider" };
        });

        // Act
        var changed = JsonElement.Parse(await InvokeAsync(harness, SaveAssetTool.ToolName, Manager(), new() { ["asset"] = boiler.Number, ["status"] = "OutOfService", ["attributes"] = new Dictionary<string, object> { ["Gas"] = "no" }, ["warranty"] = new { end = "2027-01-01" } }));
        var unknownAttribute = await InvokeAsync(harness, SaveAssetTool.ToolName, Manager(), new() { ["asset"] = boiler.ItemId, ["attributes"] = new Dictionary<string, object> { ["Colour"] = "Red" } });
        var badNumber = await InvokeAsync(harness, SaveAssetTool.ToolName, Manager(), new() { ["asset"] = boiler.ItemId, ["attributes"] = new Dictionary<string, object> { ["BTU"] = "lots" } });
        var backwards = await InvokeAsync(harness, SaveAssetTool.ToolName, Manager(), new() { ["asset"] = boiler.ItemId, ["warranty"] = new { start = "2028-01-01" } });
        var unknownOwner = await InvokeAsync(harness, SaveAssetTool.ToolName, Manager(), new() { ["asset"] = boiler.ItemId, ["ownerKind"] = "Contact", ["ownerId"] = "nobody" });
        var plate = await InvokeAsync(harness, SaveAssetTool.ToolName, Manager(), new() { ["asset"] = boiler.ItemId, ["plate"] = "ABC-123" });
        var inItself = await InvokeAsync(harness, SaveAssetTool.ToolName, Manager(), new() { ["asset"] = boiler.ItemId, ["parentAsset"] = boiler.Number });
        var newWithoutName = await InvokeAsync(harness, SaveAssetTool.ToolName, Manager(), new() { ["type"] = type.ItemId });
        var missing = await InvokeAsync(harness, SaveAssetTool.ToolName, Manager(), new() { ["asset"] = "A-99999", ["name"] = "X" });
        var stored = await FindAssetAsync(harness, boiler.ItemId);

        // Assert
        Assert.True(changed.GetProperty("saved").GetBoolean());
        Assert.False(changed.GetProperty("created").GetBoolean());
        Assert.Equal(AssetStatus.OutOfService, stored.Status);
        Assert.Equal("SN-1", stored.SerialNumber);
        Assert.Equal("60000", stored.Attributes["BTU"]);
        Assert.Equal("No", stored.Attributes["Gas"]);
        Assert.Equal(new DateOnly(2024, 1, 1), stored.Warranty.StartDate);
        Assert.Equal(new DateOnly(2027, 1, 1), stored.Warranty.EndDate);
        Assert.Equal("Old provider", stored.Warranty.Provider);
        Assert.Equal("Nothing was saved: the type Furnace has no attribute 'Colour'. Its attributes are BTU, Gas, Serviced on.", unknownAttribute);
        Assert.Equal("Nothing was saved: the attribute BTU takes a number.", badNumber);
        Assert.StartsWith("Nothing was saved: The warranty can't end before it starts.", backwards, StringComparison.Ordinal);
        Assert.StartsWith("Nothing was saved: an asset can't be owned by a Contact on this site", unknownOwner, StringComparison.Ordinal);
        Assert.StartsWith("Nothing was saved: a plate and VIN are kept only for", plate, StringComparison.Ordinal);
        Assert.Equal("Nothing was saved: An asset can't be inside itself.", inItself);
        Assert.Equal("Nothing was saved: The name is required.", newWithoutName);
        Assert.StartsWith("Nothing was saved: no asset has the ID or number 'A-99999'.", missing, StringComparison.Ordinal);
        Assert.Equal(1, await CountAssetsAsync(harness));
    }

    [Fact]
    public async Task DeleteAsset_IsRefusedWhileAnAssetIsInsideOrItIsUsed_AndDeletesOtherwise()
    {
        // Arrange
        await using var harness = await CreateAsync(services => services.AddAssetUsage<PostedAssetUsage>());
        var type = await AssetsTests.AddTypeAsync(harness);
        var boiler = await AddAssetAsync(harness, type, "Boiler");
        var pump = await AddAssetAsync(harness, type, "Pump", asset => asset.ParentAssetId = boiler.ItemId);
        var cooler = await AddAssetAsync(harness, type, PostedAssetUsage.AssetName);

        // Act
        var withChild = await InvokeAsync(harness, DeleteAssetTool.ToolName, Manager(), new() { ["asset"] = boiler.Number });
        var used = await InvokeAsync(harness, DeleteAssetTool.ToolName, Manager(), new() { ["asset"] = cooler.ItemId });
        var deleted = JsonElement.Parse(await InvokeAsync(harness, DeleteAssetTool.ToolName, Manager(), new() { ["asset"] = pump.ItemId }));
        var missing = await InvokeAsync(harness, DeleteAssetTool.ToolName, Manager(), new() { ["asset"] = pump.ItemId });

        // Assert
        Assert.Equal("Nothing was deleted: other assets are inside Boiler. Move or delete them first, or set its status to Retired with saveAsset.", withChild);
        Assert.Equal($"Nothing was deleted: {PostedAssetUsage.AssetName} is still used. {PostedAssetUsage.Reason} Set its status to Retired with saveAsset instead.", used);
        Assert.True(deleted.GetProperty("deleted").GetBoolean());
        Assert.StartsWith("Nothing was deleted: no asset has the ID or number", missing, StringComparison.Ordinal);
        Assert.Null(await FindAssetAsync(harness, pump.ItemId));
        Assert.NotNull(await FindAssetAsync(harness, boiler.ItemId));
        Assert.NotNull(await FindAssetAsync(harness, cooler.ItemId));
    }

    [Fact]
    public async Task SaveAndDeleteAssetType_WorkAsTheAssetTypesPage_AndATypeInUseIsKept()
    {
        // Arrange
        await using var harness = await CreateAsync();
        var used = await AssetsTests.AddTypeAsync(harness);

        await AddAssetAsync(harness, used, "Boiler");

        // Act
        var created = JsonElement.Parse(await InvokeAsync(harness, SaveAssetTypeTool.ToolName, Manager(), new()
        {
            ["name"] = "Van",
            ["category"] = "Vehicle",
            ["attributes"] = new object[] { new { name = "Seats", kind = "Number" }, new { name = " " } },
            ["meters"] = new object[] { new { name = "Odometer", unit = "km" }, new { name = "Fuel", unit = "%", cumulative = false } },
        }));
        var id = created.GetProperty("id").GetString();
        var renamed = JsonElement.Parse(await InvokeAsync(harness, SaveAssetTypeTool.ToolName, Manager(), new() { ["id"] = id, ["name"] = "Service van" }));
        var duplicateMeters = await InvokeAsync(harness, SaveAssetTypeTool.ToolName, Manager(), new() { ["id"] = id, ["meters"] = new object[] { new { name = "Odometer" }, new { name = "odometer" } } });
        var badKind = await InvokeAsync(harness, SaveAssetTypeTool.ToolName, Manager(), new() { ["id"] = id, ["attributes"] = new object[] { new { name = "Seats", kind = "Colour" } } });
        var stored = await harness.RunAsync(services => services.GetRequiredService<AssetTypeManager>().FindByIdAsync(id).AsTask(), commit: false);
        var inUse = await InvokeAsync(harness, DeleteAssetTypeTool.ToolName, Manager(), new() { ["id"] = used.ItemId });
        var deleted = JsonElement.Parse(await InvokeAsync(harness, DeleteAssetTypeTool.ToolName, Manager(), new() { ["id"] = id }));

        // Assert
        Assert.True(created.GetProperty("created").GetBoolean());
        Assert.False(renamed.GetProperty("created").GetBoolean());
        Assert.Equal("Service van", stored.Name);
        Assert.Equal(AssetCategory.Vehicle, stored.Category);
        Assert.Equal("Seats", Assert.Single(stored.Attributes).Name);
        Assert.Equal(AssetAttributeKind.Number, stored.Attributes[0].Kind);
        Assert.Equal(["Odometer", "Fuel"], stored.Meters.Select(meter => meter.Name));
        Assert.True(stored.Meters[0].Cumulative);
        Assert.False(stored.Meters[1].Cumulative);
        Assert.Equal("Nothing was saved: Two meters have the same name.", duplicateMeters);
        Assert.StartsWith("Nothing was saved: an attribute's kind must be one of", badKind, StringComparison.Ordinal);
        Assert.Equal("Nothing was deleted: assets use the type Equipment. Change their type first with saveAsset.", inUse);
        Assert.True(deleted.GetProperty("deleted").GetBoolean());
        Assert.Null(await harness.RunAsync(services => services.GetRequiredService<AssetTypeManager>().FindByIdAsync(id).AsTask(), commit: false));
    }

    [Fact]
    public async Task ListAssets_FiltersByStatusAndSearch_AndRefusesAnUnknownType()
    {
        await using var harness = await CreateAsync();
        var type = await AssetsTests.AddTypeAsync(harness);

        await AddAssetAsync(harness, type, "Boiler", asset => asset.SerialNumber = "SN-1");
        await AddAssetAsync(harness, type, "Old pump", asset => asset.Status = AssetStatus.Retired);

        var retired = JsonElement.Parse(await InvokeAsync(harness, ListAssetsTool.ToolName, Viewer(), new() { ["status"] = "Retired" }));
        var bySerial = JsonElement.Parse(await InvokeAsync(harness, ListAssetsTool.ToolName, Viewer(), new() { ["search"] = "SN-1" }));
        var unknown = await InvokeAsync(harness, ListAssetsTool.ToolName, Viewer(), new() { ["type"] = "Rocket" });

        Assert.Equal("Old pump", Assert.Single(retired.GetProperty("items").EnumerateArray()).GetProperty("name").GetString());
        Assert.Equal("Boiler", Assert.Single(bySerial.GetProperty("items").EnumerateArray()).GetProperty("name").GetString());
        Assert.Equal("Equipment", bySerial.GetProperty("items")[0].GetProperty("type").GetString());
        Assert.StartsWith("No asset type is called 'Rocket'.", unknown, StringComparison.Ordinal);
    }

    [Fact]
    public async Task GetAsset_GivesTheWarrantyHierarchyAndReadings_AndReportsAnUnknownAsset()
    {
        await using var harness = await CreateAsync();
        var type = await AssetsTests.AddTypeAsync(harness);
        var boiler = await AddAssetAsync(harness, type, "Boiler", asset => asset.Warranty = new AssetWarranty { StartDate = new DateOnly(2025, 6, 1), EndDate = new DateOnly(2030, 5, 31), Provider = "Carrier" });

        await AddAssetAsync(harness, type, "Pump", asset => asset.ParentAssetId = boiler.ItemId);
        await harness.RunAsync(services => services.GetRequiredService<AssetService>().RecordReadingAsync(new AssetMeterReading { AssetId = boiler.ItemId, Meter = "Hours run", Value = 42, Utc = CalendarTestHarness.Now.AddHours(-1) }));

        var result = JsonElement.Parse(await InvokeAsync(harness, GetAssetTool.ToolName, Viewer(), new() { ["asset"] = boiler.Number }));
        var unknown = await InvokeAsync(harness, GetAssetTool.ToolName, Viewer(), new() { ["asset"] = "A-99999" });

        Assert.Equal(boiler.ItemId, result.GetProperty("id").GetString());
        Assert.True(result.GetProperty("warranty").GetProperty("coversToday").GetBoolean());
        Assert.Equal("2030-05-31", result.GetProperty("warranty").GetProperty("end").GetString());
        Assert.Equal("Pump", Assert.Single(result.GetProperty("contains").EnumerateArray()).GetProperty("name").GetString());
        Assert.Equal(42m, Assert.Single(result.GetProperty("latestReadings").EnumerateArray()).GetProperty("value").GetDecimal());
        Assert.Equal("No asset has the ID or number 'A-99999'. Use listAssets to find it.", unknown);
    }

    [Fact]
    public async Task RecordAssetMeterReading_RecordsAReading_AndACumulativeMeterCannotGoDown()
    {
        await using var harness = await CreateAsync();
        var type = await AssetsTests.AddTypeAsync(harness);
        var forklift = await AddAssetAsync(harness, type, "Forklift");

        var recorded = JsonElement.Parse(await InvokeAsync(harness, RecordAssetMeterReadingTool.ToolName, Manager(), new() { ["asset"] = forklift.ItemId, ["meter"] = "hours run", ["value"] = 120, ["at"] = "2026-11-02T08:00" }));
        var lower = await InvokeAsync(harness, RecordAssetMeterReadingTool.ToolName, Manager(), new() { ["asset"] = forklift.ItemId, ["meter"] = "Hours run", ["value"] = 110 });
        var readings = await harness.RunAsync(services => services.GetRequiredService<AssetService>().ReadingsAsync(forklift.ItemId), commit: false);

        Assert.True(recorded.GetProperty("recorded").GetBoolean());
        Assert.Equal("Hours run", recorded.GetProperty("meter").GetString());
        Assert.Equal("Nothing was recorded: Hours run only goes up: the last reading was 120.", lower);
        Assert.Equal(120m, Assert.Single(readings).Value);
        Assert.Equal("admin", Assert.Single(readings).RecordedBy);
    }

    [Theory]
    [MemberData(nameof(ToolNames))]
    public void Tool_IsRegisteredWithItsTextsAndApproval(string toolName)
    {
        var tools = WorkforceTimeOffAdminAIToolTests.GetTools(typeof(AIToolsStartup));

        Assert.True(tools.TryGetValue(toolName, out var tool), $"The tool '{toolName}' is not registered.");
        Assert.False(string.IsNullOrWhiteSpace(tool.Title));
        Assert.False(string.IsNullOrWhiteSpace(tool.Description));
        Assert.Equal("Field Service", tool.Category);
        Assert.True(tool.IsSelectable());
        Assert.Equal(_destructiveTools.Contains(toolName), tool.RequiresApproval);
        Assert.Equal(toolName, Create(toolName).Name);
    }

    [Fact]
    public void Startup_RegistersSevenTools_AndAnAssetTypeKindSavedByItsOwnTools_OnTheAssetsFeature()
    {
        var tools = WorkforceTimeOffAdminAIToolTests.GetTools(typeof(AIToolsStartup));
        var services = new ServiceCollection();

        new AIToolsStartup(new PassThroughStringLocalizer<AIToolsStartup>()).ConfigureServices(services);

        using var provider = services.BuildServiceProvider();
        var kinds = provider.GetRequiredService<IOptions<AIRecordKindOptions>>().Value.Kinds;
        var kind = Assert.Single(kinds.Values);
        var required = typeof(AIToolsStartup).GetCustomAttributes(typeof(RequireFeaturesAttribute), inherit: false).Cast<RequireFeaturesAttribute>().Single();
        var feature = typeof(AIToolsStartup).GetCustomAttributes(typeof(FeatureAttribute), inherit: false).Cast<FeatureAttribute>().Single();

        Assert.Equal(7, tools.Count);
        Assert.Equal(2, tools.Values.Count(tool => tool.RequiresApproval));
        Assert.Equal("assetType", kind.Name);
        Assert.False(kind.CanWrite);
        Assert.Equal(SaveAssetTypeTool.ToolName, kind.SaveToolName);
        Assert.Equal(DeleteAssetTypeTool.ToolName, kind.DeleteToolName);
        Assert.Equal(AssetsPermissions.ManageAssets, kind.Permission);
        Assert.Contains(AIFeatureIds.Agent, required.RequiredFeatureNames);
        Assert.Equal(AssetsConstants.Features.Assets, feature.FeatureName);
    }

    [Fact]
    public void AgentStartup_AddsTheAssetsAgent_WithTheAssetToolsAndTheRecordToolsToReadTypes()
    {
        var services = new ServiceCollection();

        new AIAgentStartup(new PassThroughStringLocalizer<AIAgentStartup>()).ConfigureServices(services);

        using var provider = services.BuildServiceProvider();
        var agent = provider.GetRequiredService<IOptions<CrestApps.Core.AI.Agents.AIAgentOptions>>().Value.Agents[AIAgentStartup.AssetsAgentName];
        var required = typeof(AIAgentStartup).GetCustomAttributes(typeof(RequireFeaturesAttribute), inherit: false).Cast<RequireFeaturesAttribute>().Single();
        var feature = typeof(AIAgentStartup).GetCustomAttributes(typeof(FeatureAttribute), inherit: false).Cast<FeatureAttribute>().Single();

        Assert.Equal("Assets Agent", agent.DisplayText);
        Assert.False(string.IsNullOrWhiteSpace(agent.Description));
        Assert.False(string.IsNullOrWhiteSpace(agent.Instructions));
        Assert.All(NewTools, toolName => Assert.Contains(toolName, agent.ToolNames));
        Assert.Contains("listRecords", agent.ToolNames);
        Assert.Contains("getRecord", agent.ToolNames);
        Assert.DoesNotContain("saveRecord", agent.ToolNames);
        Assert.True(agent.ToolNames.Count <= 20);
        Assert.Contains(AIFeatureIds.Agent, required.RequiredFeatureNames);
        Assert.Equal(AssetsConstants.Features.Assets, feature.FeatureName);
    }

    private static AIFunction Create(string toolName)
        => toolName switch
        {
            ListAssetsTool.ToolName => new ListAssetsTool(),
            GetAssetTool.ToolName => new GetAssetTool(),
            RecordAssetMeterReadingTool.ToolName => new RecordAssetMeterReadingTool(),
            SaveAssetTool.ToolName => new SaveAssetTool(),
            DeleteAssetTool.ToolName => new DeleteAssetTool(),
            SaveAssetTypeTool.ToolName => new SaveAssetTypeTool(),
            DeleteAssetTypeTool.ToolName => new DeleteAssetTypeTool(),
            _ => throw new ArgumentOutOfRangeException(nameof(toolName), toolName, "Unknown tool."),
        };

    private static Task<string> InvokeAsync(CalendarTestHarness harness, string toolName, ClaimsPrincipal user, Dictionary<string, object> arguments)
        => WorkforceTimeOffAdminAIToolTests.InvokeAsync(harness, Create(toolName), user, arguments);

    private static ClaimsPrincipal Viewer()
        => CalendarTestHarness.User("viewer", AssetsPermissions.ViewAssets.Name);

    private static ClaimsPrincipal Manager()
        => CalendarTestHarness.User("admin", AssetsPermissions.ManageAssets.Name);

    private static Task<CalendarTestHarness> CreateAsync(Action<IServiceCollection> configure = null)
        => AssetsTests.CreateAsync(services =>
        {
            services.AddSingleton<IHttpContextAccessor, HttpContextAccessor>();
            services.AddSingleton(WorkforceTimeOffAdminAIToolTests.LocalClock(() => CalendarTestHarness.Now));
            configure?.Invoke(services);
        });

    private static Task<AssetType> AddTypeWithAttributesAsync(CalendarTestHarness harness)
        => harness.RunAsync(async services =>
        {
            var manager = services.GetRequiredService<AssetTypeManager>();
            var type = await manager.NewAsync();

            type.Name = "Furnace";
            type.Category = AssetCategory.CustomerUnit;
            type.Attributes =
            [
                new AssetAttributeDefinition { Name = "BTU", Kind = AssetAttributeKind.Number },
                new AssetAttributeDefinition { Name = "Gas", Kind = AssetAttributeKind.YesNo },
                new AssetAttributeDefinition { Name = "Serviced on", Kind = AssetAttributeKind.Date },
            ];
            await manager.CreateAsync(type);

            return type;
        });

    private static Task<Asset> FindAssetAsync(CalendarTestHarness harness, string id)
        => harness.RunAsync(services => services.GetRequiredService<AssetManager>().FindByIdAsync(id).AsTask(), commit: false);

    private static Task<int> CountAssetsAsync(CalendarTestHarness harness)
        => harness.RunAsync(async services => (await services.GetRequiredService<AssetManager>().GetAllAsync()).Count(), commit: false);

    private static Task<Asset> AddAssetAsync(CalendarTestHarness harness, AssetType type, string name, Action<Asset> configure = null)
        => harness.RunAsync(async services =>
        {
            var manager = services.GetRequiredService<AssetManager>();
            var asset = await manager.NewAsync();

            asset.Name = name;
            asset.AssetTypeId = type.ItemId;
            configure?.Invoke(asset);
            await manager.CreateAsync(asset);

            return asset;
        });
}
