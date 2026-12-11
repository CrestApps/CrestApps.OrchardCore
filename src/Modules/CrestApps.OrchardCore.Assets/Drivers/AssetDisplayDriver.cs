using CrestApps.OrchardCore.Assets.Core.Indexes;
using CrestApps.OrchardCore.Assets.Core.Services;
using CrestApps.OrchardCore.Assets.Fleet;
using CrestApps.OrchardCore.Assets.Models;
using CrestApps.OrchardCore.Assets.Services;
using CrestApps.OrchardCore.Assets.ViewModels;
using Microsoft.AspNetCore.Mvc.Rendering;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using YesSql;
using Asset = CrestApps.OrchardCore.Assets.Models.Asset;
using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.Assets.Drivers;

/// <summary>
/// The main section of the asset editor: details, owner and place, installation and warranty, the values the asset's
/// type records, the fleet details and the documents. Other modules add their own sections to the editor with display
/// drivers of <see cref="Asset"/>.
/// </summary>
internal sealed class AssetDisplayDriver : DisplayDriver<Asset>
{
    private readonly AssetTypeManager _typeManager;
    private readonly AssetOwnerDirectory _owners;
    private readonly ISession _session;
    private readonly bool _fleet;

    internal readonly IStringLocalizer S;

    public AssetDisplayDriver(
        AssetTypeManager typeManager,
        AssetOwnerDirectory owners,
        ISession session,
        IEnumerable<FleetFeature> fleet,
        IStringLocalizer<AssetDisplayDriver> stringLocalizer)
    {
        _typeManager = typeManager;
        _owners = owners;
        _session = session;
        _fleet = fleet.Any();
        S = stringLocalizer;
    }

    public override IDisplayResult Edit(Asset asset, BuildEditorContext context)
    {
        // The editor is one shape for each card, each a copy of the asset's values, so every card renders its own rows
        // while the fields keep posting under the same prefix. Each shape reads only what its card shows.
        return Combine(
            Initialize<AssetEditViewModel>("AssetFields_Edit", async model =>
            {
                FillValues(model, asset, context);
                await FillTypeAsync(model);
            }).Location(l => l.Zone("Content", "1").Card(S["Details"], "10")),
            Initialize<AssetEditViewModel>("AssetOwner_Edit", async model =>
            {
                FillValues(model, asset, context);
                await FillOwnerAsync(model);
            }).Location(l => l.Zone("Content", "2").Card(S["Owner and Place"], "20")),
            Initialize<AssetEditViewModel>("AssetWarranty_Edit", model => FillValues(model, asset, context))
                .Location(l => l.Zone("Content", "3").Card(S["Installation and Warranty"], "30")),
            Initialize<AssetEditViewModel>("AssetAttributes_Edit", async model =>
            {
                FillValues(model, asset, context);
                await FillTypeAsync(model);
            }).Location(l => l.Zone("Content", "4").Card(S["Type Details"], "40")),
            Initialize<AssetEditViewModel>("AssetDocuments_Edit", model => FillValues(model, asset, context))
                .Location(l => l.Zone("Content", "5").Card(S["Documents"], "50")),
            Initialize<AssetEditViewModel>("AssetVehicle_Edit", async model =>
            {
                FillValues(model, asset, context);
                await FillTypeAsync(model);
            }).Location(l => l.Zone("Content", "6").Card(S["Vehicle"], "55")),
            Initialize<AssetEditViewModel>("AssetFleet_Edit", async model =>
            {
                FillValues(model, asset, context);
                await FillTypeAsync(model);
            }).Location(l => l.Zone("Content", "6").Card(S["Fleet"], "60")));
    }

    private static void FillValues(AssetEditViewModel model, Asset asset, BuildEditorContext context)
        => AssetEditorRules.Fill(model, asset, context.IsNew);

    private async Task FillTypeAsync(AssetEditViewModel model)
    {
        var types = (await _typeManager.GetAllAsync()).OrderBy(type => type.Name, StringComparer.CurrentCultureIgnoreCase).ToList();

        model.Type = types.FirstOrDefault(type => type.ItemId == model.AssetTypeId);
        model.TypeOptions = [.. types.Select(type => new SelectListItem(type.Name, type.ItemId, type.ItemId == model.AssetTypeId))];
        model.ShowFleet = AssetEditorRules.HasFleetDetails(model.Type, _fleet);
        model.ShowVehicle = AssetEditorRules.HasVehicleDetails(model.Type, _fleet);
    }

    private async Task FillOwnerAsync(AssetEditViewModel model)
    {
        model.ParentOptions = [.. (await _session.QueryIndex<AssetIndex>(index => index.ItemId != model.AssetId, collection: AssetsConstants.CollectionName).ListAsync())
            .Where(index => index.ItemId != model.AssetId)
            .OrderBy(index => index.Name, StringComparer.CurrentCultureIgnoreCase)
            .Select(index => new SelectListItem($"{index.Name} ({index.Number})", index.ItemId, index.ItemId == model.ParentAssetId))];
        model.OwnerKinds = [.. _owners.Kinds.Union(model.OwnerKind == AssetOwnerKind.Internal ? [] : [model.OwnerKind])];
        model.OwnerName = model.OwnerKind == AssetOwnerKind.Internal ? null : await _owners.GetNameAsync(model.OwnerKind, model.OwnerId) ?? model.OwnerId;
    }

    public override async Task<IDisplayResult> UpdateAsync(Asset asset, UpdateEditorContext context)
    {
        var model = new AssetEditViewModel();

        await context.Updater.TryUpdateModelAsync(model, Prefix);

        var type = string.IsNullOrEmpty(model.AssetTypeId) ? null : await _typeManager.FindByIdAsync(model.AssetTypeId);

        AssetEditorRules.Apply(asset, model, type, _fleet);

        return Edit(asset, context);
    }
}
