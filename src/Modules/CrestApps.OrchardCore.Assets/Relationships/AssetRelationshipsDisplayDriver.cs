using CrestApps.OrchardCore.Assets.Core.Services;
using CrestApps.OrchardCore.Assets.Models;
using CrestApps.OrchardCore.Assets.Services;
using CrestApps.OrchardCore.Records;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.Extensions.Localization;
using OrchardCore;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using Asset = CrestApps.OrchardCore.Assets.Models.Asset;

namespace CrestApps.OrchardCore.Assets.Relationships;

/// <summary>
/// The Relationships card of an asset's page: the configuration items it is linked to, by kind, what a failure of it
/// would impact, and a form to link it to another asset.
/// </summary>
internal sealed class AssetRelationshipsDisplayDriver : DisplayDriver<Asset>
{
    private const int MaxImpactRows = 25;

    private readonly IRecordLinkService _links;
    private readonly IAssetImpactService _impact;
    private readonly AssetStore _assets;
    private readonly IAuthorizationService _authorizationService;
    private readonly IHttpContextAccessor _httpContextAccessor;

    internal readonly IStringLocalizer S;

    public AssetRelationshipsDisplayDriver(
        IRecordLinkService links,
        IAssetImpactService impact,
        AssetStore assets,
        IAuthorizationService authorizationService,
        IHttpContextAccessor httpContextAccessor,
        IStringLocalizer<AssetRelationshipsDisplayDriver> stringLocalizer)
    {
        _links = links;
        _impact = impact;
        _assets = assets;
        _authorizationService = authorizationService;
        _httpContextAccessor = httpContextAccessor;
        S = stringLocalizer;
    }

    public override async Task<IDisplayResult> DisplayAsync(Asset asset, BuildDisplayContext context)
    {
        if (context.DisplayType != OrchardCoreConstants.DisplayType.DetailAdmin
            || string.IsNullOrEmpty(asset.ItemId)
            || _httpContextAccessor.HttpContext?.User is not { } user)
        {
            return null;
        }

        var cancellationToken = _httpContextAccessor.HttpContext.RequestAborted;
        var record = new RecordRef(AssetsConstants.RecordKind, asset.ItemId);
        var links = (await _links.ListAsync(record, user, cancellationToken))
            .Where(link => AssetLinkKinds.IsRelationship(link.Kind) && string.Equals(link.Record.Kind, AssetsConstants.RecordKind, StringComparison.OrdinalIgnoreCase))
            .ToList();
        var impact = await _impact.GetImpactAsync(asset.ItemId, cancellationToken: cancellationToken);
        var ids = links.Select(link => link.Record.Id).Concat(impact.Take(MaxImpactRows).Select(item => item.AssetId)).Distinct(StringComparer.Ordinal).ToArray();
        var names = ids.Length == 0 ? new Dictionary<string, Asset>(StringComparer.Ordinal) : (await _assets.GetAsync(ids, cancellationToken)).ToDictionary(item => item.ItemId, StringComparer.Ordinal);
        var canManage = await _authorizationService.AuthorizeAsync(user, AssetsPermissions.ManageAssets);

        return Initialize<AssetRelationshipsViewModel>("AssetRelationships", model =>
        {
            model.AssetId = asset.ItemId;
            model.CanManage = canManage;
            model.Relationships = [.. links
                .Select(link => new AssetRelationshipItem
                {
                    Kind = link.Kind,
                    KindName = AssetLinkKindNames.Get(S, link.Kind),
                    AssetId = link.Record.Id,
                    Name = names.GetValueOrDefault(link.Record.Id)?.Name ?? link.Record.Id,
                    Number = names.GetValueOrDefault(link.Record.Id)?.Number,
                })
                .OrderBy(item => item.KindName, StringComparer.CurrentCultureIgnoreCase)
                .ThenBy(item => item.Name, StringComparer.CurrentCultureIgnoreCase)];
            model.ImpactCount = impact.Count;
            model.Impact = [.. impact.Take(MaxImpactRows).Select(item => new AssetRelationshipItem
            {
                Kind = item.Kind,
                KindName = AssetLinkKindNames.Get(S, item.Kind),
                AssetId = item.AssetId,
                Name = names.GetValueOrDefault(item.AssetId)?.Name ?? item.AssetId,
                Number = names.GetValueOrDefault(item.AssetId)?.Number,
                Depth = item.Depth,
            })];
            model.Kinds = [.. AssetLinkKinds.All.Select(kind => new SelectListItem(AssetLinkKindNames.Get(S, kind), kind))];
        }).Location(OrchardCoreConstants.DisplayType.DetailAdmin, "Content:10");
    }
}

/// <summary>
/// The names people see for the relationship kinds.
/// </summary>
internal static class AssetLinkKindNames
{
    /// <summary>
    /// Gets the name of a kind.
    /// </summary>
    /// <param name="S">The string localizer.</param>
    /// <param name="kind">The kind.</param>
    /// <returns>The name.</returns>
    public static string Get(IStringLocalizer S, string kind)
        => kind switch
        {
            AssetLinkKinds.DependsOn => S["Depends on"],
            AssetLinkKinds.DependedOnBy => S["Needed by"],
            AssetLinkKinds.RunsOn => S["Runs on"],
            AssetLinkKinds.Hosts => S["Hosts"],
            AssetLinkKinds.ConnectedTo => S["Connected to"],
            AssetLinkKinds.InstalledOn => S["Installed on"],
            AssetLinkKinds.HasInstalled => S["Has installed"],
            AssetLinkKinds.Contains => S["Contains"],
            AssetLinkKinds.ContainedIn => S["Contained in"],
            AssetLinkKinds.BackedUpBy => S["Backed up by"],
            AssetLinkKinds.BacksUp => S["Backs up"],
            _ => kind,
        };
}

/// <summary>
/// What the Relationships card of an asset's page shows.
/// </summary>
public class AssetRelationshipsViewModel
{
    /// <summary>
    /// Gets or sets the asset.
    /// </summary>
    public string AssetId { get; set; }

    /// <summary>
    /// Gets or sets whether the person may change the relationships.
    /// </summary>
    public bool CanManage { get; set; }

    /// <summary>
    /// Gets or sets the configuration items the asset is linked to.
    /// </summary>
    public IReadOnlyList<AssetRelationshipItem> Relationships { get; set; } = [];

    /// <summary>
    /// Gets or sets the first assets a failure would impact.
    /// </summary>
    public IReadOnlyList<AssetRelationshipItem> Impact { get; set; } = [];

    /// <summary>
    /// Gets or sets how many assets a failure would impact.
    /// </summary>
    public int ImpactCount { get; set; }

    /// <summary>
    /// Gets or sets the kinds a person may pick.
    /// </summary>
    public IReadOnlyList<SelectListItem> Kinds { get; set; } = [];
}

/// <summary>
/// An asset in the Relationships card.
/// </summary>
public class AssetRelationshipItem
{
    /// <summary>
    /// Gets or sets the kind, read from the asset of the page.
    /// </summary>
    public string Kind { get; set; }

    /// <summary>
    /// Gets or sets the kind as people see it.
    /// </summary>
    public string KindName { get; set; }

    /// <summary>
    /// Gets or sets the other asset.
    /// </summary>
    public string AssetId { get; set; }

    /// <summary>
    /// Gets or sets its name.
    /// </summary>
    public string Name { get; set; }

    /// <summary>
    /// Gets or sets its number.
    /// </summary>
    public string Number { get; set; }

    /// <summary>
    /// Gets or sets how many relationships away it is, in the impact list.
    /// </summary>
    public int Depth { get; set; }
}
