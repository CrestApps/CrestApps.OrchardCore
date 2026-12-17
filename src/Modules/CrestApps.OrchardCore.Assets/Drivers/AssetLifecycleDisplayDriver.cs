using CrestApps.OrchardCore.Assets.Models;
using Microsoft.Extensions.Localization;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Localization;
using Asset = CrestApps.OrchardCore.Assets.Models.Asset;

namespace CrestApps.OrchardCore.Assets.Drivers;

/// <summary>
/// The Life Cycle card of the asset editor: where the asset is in its life as a configuration item, the keys other
/// systems know it by, and the fields kept by hand, which discovery doesn't overwrite.
/// </summary>
internal sealed class AssetLifecycleDisplayDriver : DisplayDriver<Asset>
{
    private static readonly LocalizationSource _lifeCycleSource = LocalizationSource.Create<AssetLifecycleDisplayDriver>("Life cycle");

    internal readonly IStringLocalizer S;

    public AssetLifecycleDisplayDriver(IStringLocalizer<AssetLifecycleDisplayDriver> stringLocalizer)
    {
        S = stringLocalizer;
    }

    public override IDisplayResult Edit(Asset asset, BuildEditorContext context)
        => Initialize<AssetLifecycleViewModel>("AssetLifecycle_Edit", model =>
        {
            model.LifecycleState = asset.LifecycleState;
            model.ExternalKeys = [.. asset.ExternalKeys ?? []];
            model.ManualFields = [.. asset.ManualFields ?? []];
            model.KeptFields = [.. asset.ManualFields ?? []];
        }).Location(l => l.Zone("Content", "5").Card(_lifeCycleSource, "45"));

    public override async Task<IDisplayResult> UpdateAsync(Asset asset, UpdateEditorContext context)
    {
        var model = new AssetLifecycleViewModel();

        await context.Updater.TryUpdateModelAsync(model, Prefix);

        asset.LifecycleState = model.LifecycleState;

        // A person may give back a field kept by hand, so discovery writes it again; never add one here.
        var kept = (model.KeptFields ?? []).ToHashSet(StringComparer.OrdinalIgnoreCase);

        asset.ManualFields = [.. (asset.ManualFields ?? []).Where(kept.Contains)];

        return Edit(asset, context);
    }
}

/// <summary>
/// The Life Cycle card of the asset editor.
/// </summary>
public class AssetLifecycleViewModel
{
    /// <summary>
    /// Gets or sets the life cycle state.
    /// </summary>
    public AssetLifecycleState? LifecycleState { get; set; }

    /// <summary>
    /// Gets or sets the keys other systems know the asset by, shown only.
    /// </summary>
    [Microsoft.AspNetCore.Mvc.ModelBinding.BindNever]
    public IReadOnlyList<AssetExternalKey> ExternalKeys { get; set; } = [];

    /// <summary>
    /// Gets or sets the fields kept by hand when the editor was opened.
    /// </summary>
    [Microsoft.AspNetCore.Mvc.ModelBinding.BindNever]
    public IReadOnlyList<string> ManualFields { get; set; } = [];

    /// <summary>
    /// Gets or sets the fields still kept by hand.
    /// </summary>
    public List<string> KeptFields { get; set; } = [];
}
