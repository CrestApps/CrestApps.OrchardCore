using CrestApps.Core.AI;
using CrestApps.OrchardCore.AI.Records;
using CrestApps.OrchardCore.Assets.AI;
using CrestApps.OrchardCore.Assets.Core.Services;
using CrestApps.OrchardCore.Assets.Models;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Assets;

/// <summary>
/// Adds the asset AI tools when the Orchard Core AI Agent feature is on: the asset list, one asset with its warranty,
/// hierarchy and readings, recording a meter reading, saving and deleting assets, and saving and deleting asset types.
/// Asset types are listed and read through the generic record tools; their editor posts rows of attributes and meters,
/// so they are saved and deleted by their own tools. Each tool works only for a signed-in person with the permission of
/// the Assets pages.
/// </summary>
[Feature(AssetsConstants.Features.Assets)]
[RequireFeatures(AIFeatureIds.Agent)]
public sealed class AIToolsStartup : StartupBase
{
    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="AIToolsStartup"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public AIToolsStartup(IStringLocalizer<AIToolsStartup> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc />
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddCoreAITool<ListAssetsTool>(ListAssetsTool.ToolName)
            .WithTitle(S["List assets"])
            .WithDescription(S["Lists assets filtered by type, owner, status and a search on name, number or serial number, with paging."])
            .WithCategory(S["Field Service"])
            .Selectable();

        services.AddCoreAITool<GetAssetTool>(GetAssetTool.ToolName)
            .WithTitle(S["Get asset"])
            .WithDescription(S["Gets one asset: type and attributes, owner, location, status, warranty and whether it covers today, the assets it sits in and those inside it, its latest meter readings and, with Fleet, its vehicle details and calendar."])
            .WithCategory(S["Field Service"])
            .Selectable();

        services.AddCoreAITool<RecordAssetMeterReadingTool>(RecordAssetMeterReadingTool.ToolName)
            .WithTitle(S["Record asset meter reading"])
            .WithDescription(S["Records a reading of one of an asset's meters (such as hours or kilometres) at a time. A cumulative meter cannot go down."])
            .WithCategory(S["Field Service"])
            .Selectable();

        services.AddCoreAITool<SaveAssetTool>(SaveAssetTool.ToolName)
            .WithTitle(S["Save Asset"])
            .WithDescription(S["Creates or changes an asset: type, number, name, serial number, maker, model, status, owner, the asset it is part of, install date, place, warranty, attribute values, documents and, with Fleet, plate, VIN, capacity, fuel, booking, stock and default driver."])
            .WithCategory(S["Field Service"])
            .Selectable();

        services.AddCoreAITool<DeleteAssetTool>(DeleteAssetTool.ToolName)
            .WithTitle(S["Delete Asset"])
            .WithDescription(S["Deletes an asset with nothing inside it and nothing using it; otherwise says to set it Retired."])
            .WithCategory(S["Field Service"])
            .Selectable()
            .AsDestructive();

        services.AddCoreAITool<SaveAssetTypeTool>(SaveAssetTypeTool.ToolName)
            .WithTitle(S["Save Asset Type"])
            .WithDescription(S["Creates or changes an asset type: name, category, description, the attributes its assets record and the meters they are read on."])
            .WithCategory(S["Field Service"])
            .Selectable();

        services.AddCoreAITool<DeleteAssetTypeTool>(DeleteAssetTypeTool.ToolName)
            .WithTitle(S["Delete Asset Type"])
            .WithDescription(S["Deletes an asset type that no asset uses."])
            .WithCategory(S["Field Service"])
            .Selectable()
            .AsDestructive();

        // The Asset Types page's editor is a view model with rows of attributes and meters, not a display driver of the
        // type, so the record tools only list and read asset types; saveAssetType and deleteAssetType write them.
        services.AddAIRecordKind<AssetType>("assetType", kind => kind
            .WithTitle(S["Asset type"])
            .WithDescription(S["an asset type (furnace, van, ladder...) with its category, the attributes its assets have and the meters they are read on"])
            .WithPermission(AssetsPermissions.ManageAssets)
            .UseCatalogManager<AssetTypeManager>()
            .WithProjection(type => new
            {
                id = type.ItemId,
                name = type.Name,
                category = type.Category.ToString(),
                description = type.Description,
                attributes = (type.Attributes ?? new List<AssetAttributeDefinition>()).Select(attribute => new { name = attribute.Name, kind = attribute.Kind.ToString() }).ToList(),
                meters = (type.Meters ?? new List<MeterDefinition>()).Select(meter => new { name = meter.Name, unit = meter.Unit, cumulative = meter.Cumulative }).ToList(),
            })
            .ReadOnly(SaveAssetTypeTool.ToolName, DeleteAssetTypeTool.ToolName));
    }
}
