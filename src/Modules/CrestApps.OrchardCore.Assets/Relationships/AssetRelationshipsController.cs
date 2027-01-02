using CrestApps.OrchardCore.Assets.Models;
using CrestApps.OrchardCore.Records;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Localization;
using OrchardCore.Admin;
using OrchardCore.DisplayManagement.Notify;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Assets.Relationships;

/// <summary>
/// Links an asset to another configuration item, or removes the link, from the Relationships card of its page.
/// </summary>
[Feature(AssetsConstants.Features.Relationships)]
public sealed class AssetRelationshipsController : Controller
{
    private readonly IRecordLinkService _links;
    private readonly IAuthorizationService _authorizationService;
    private readonly INotifier _notifier;

    internal readonly IHtmlLocalizer H;

    /// <summary>
    /// Initializes a new instance of the <see cref="AssetRelationshipsController"/> class.
    /// </summary>
    /// <param name="links">The record link service.</param>
    /// <param name="authorizationService">The authorization service.</param>
    /// <param name="notifier">The notifier.</param>
    /// <param name="htmlLocalizer">The HTML localizer.</param>
    public AssetRelationshipsController(IRecordLinkService links, IAuthorizationService authorizationService, INotifier notifier, IHtmlLocalizer<AssetRelationshipsController> htmlLocalizer)
    {
        _links = links;
        _authorizationService = authorizationService;
        _notifier = notifier;
        H = htmlLocalizer;
    }

    /// <summary>
    /// Links the asset to another one.
    /// </summary>
    /// <param name="id">The asset.</param>
    /// <param name="kind">How the asset relates to the other one.</param>
    /// <param name="otherAssetId">The other asset.</param>
    /// <returns>The asset's page.</returns>
    [HttpPost]
    [Admin("assets/view/{id}/relationships/link", "AssetsRelationshipLink")]
    public async Task<IActionResult> Link(string id, string kind, string otherAssetId)
    {
        if (!await _authorizationService.AuthorizeAsync(User, AssetsPermissions.ManageAssets))
        {
            return Forbid();
        }

        if (!AssetLinkKinds.IsRelationship(kind) || string.IsNullOrWhiteSpace(otherAssetId))
        {
            await _notifier.ErrorAsync(H["Choose how the assets relate and the other asset."]);

            return Back(id);
        }

        var result = await _links.LinkAsync(Asset(id), Asset(otherAssetId.Trim()), kind, User, HttpContext.RequestAborted);

        await NotifyAsync(result, H["The relationship was saved."]);

        return Back(id);
    }

    /// <summary>
    /// Removes a link of the asset.
    /// </summary>
    /// <param name="id">The asset.</param>
    /// <param name="kind">The kind, read from the asset.</param>
    /// <param name="otherAssetId">The other asset.</param>
    /// <returns>The asset's page.</returns>
    [HttpPost]
    [Admin("assets/view/{id}/relationships/unlink", "AssetsRelationshipUnlink")]
    public async Task<IActionResult> Unlink(string id, string kind, string otherAssetId)
    {
        if (!await _authorizationService.AuthorizeAsync(User, AssetsPermissions.ManageAssets))
        {
            return Forbid();
        }

        if (!AssetLinkKinds.IsRelationship(kind) || string.IsNullOrWhiteSpace(otherAssetId))
        {
            return Back(id);
        }

        var result = await _links.UnlinkAsync(Asset(id), Asset(otherAssetId), kind, User, HttpContext.RequestAborted);

        await NotifyAsync(result, H["The relationship was removed."]);

        return Back(id);
    }

    private async Task NotifyAsync(RecordLinkResult result, LocalizedHtmlString success)
    {
        if (result.Succeeded)
        {
            await _notifier.SuccessAsync(success);

            return;
        }

        foreach (var error in result.Errors)
        {
            await _notifier.ErrorAsync(new LocalizedHtmlString(error, "{0}", false, error));
        }
    }

    private RedirectToActionResult Back(string id)
        => RedirectToAction("Details", "Assets", new { area = AssetsConstants.Features.Assets, id });

    private static RecordRef Asset(string id)
        => new(AssetsConstants.RecordKind, id);
}
