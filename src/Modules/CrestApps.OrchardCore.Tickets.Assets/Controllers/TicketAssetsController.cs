using System.Security.Claims;
using CrestApps.OrchardCore.Assets;
using CrestApps.OrchardCore.Assets.Core.Services;
using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.Tickets.Assets.Services;
using CrestApps.OrchardCore.Tickets.Models;
using CrestApps.OrchardCore.Tickets.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Localization;
using OrchardCore.ContentManagement;
using OrchardCore.Admin;
using OrchardCore.DisplayManagement.Notify;

namespace CrestApps.OrchardCore.Tickets.Assets.Controllers;

/// <summary>
/// Links a ticket to an asset it affects, or removes the link, from the ticket page's Assets panel.
/// </summary>
public sealed class TicketAssetsController : Controller
{
    private readonly ITicketService _tickets;
    private readonly ITicketAccessService _access;
    private readonly AssetStore _assets;
    private readonly IAuthorizationService _authorizationService;
    private readonly INotifier _notifier;

    internal readonly IHtmlLocalizer H;

    /// <summary>
    /// Initializes a new instance of the <see cref="TicketAssetsController"/> class.
    /// </summary>
    public TicketAssetsController(
        ITicketService tickets,
        ITicketAccessService access,
        AssetStore assets,
        IAuthorizationService authorizationService,
        INotifier notifier,
        IHtmlLocalizer<TicketAssetsController> htmlLocalizer)
    {
        _tickets = tickets;
        _access = access;
        _assets = assets;
        _authorizationService = authorizationService;
        _notifier = notifier;
        H = htmlLocalizer;
    }

    /// <summary>
    /// Links the ticket to an asset of its account.
    /// </summary>
    /// <param name="id">The ticket.</param>
    /// <param name="assetId">The asset.</param>
    /// <returns>The ticket page.</returns>
    [HttpPost]
    [Admin("ticket/{id}/assets/link", "TicketsAssetLink")]
    public Task<IActionResult> Link(string id, string assetId)
        => ChangeAsync(id, assetId, link: true);

    /// <summary>
    /// Removes the link between the ticket and an asset.
    /// </summary>
    /// <param name="id">The ticket.</param>
    /// <param name="assetId">The asset.</param>
    /// <returns>The ticket page.</returns>
    [HttpPost]
    [Admin("ticket/{id}/assets/unlink", "TicketsAssetUnlink")]
    public Task<IActionResult> Unlink(string id, string assetId)
        => ChangeAsync(id, assetId, link: false);

    private async Task<IActionResult> ChangeAsync(string id, string assetId, bool link)
    {
        var cancellationToken = HttpContext.RequestAborted;

        if (await _tickets.GetAsync(id) is not { } ticket)
        {
            return NotFound();
        }

        if (!await _access.CanAsync(User, ticket, TicketOperation.Edit, cancellationToken)
            || !await _authorizationService.AuthorizeAsync(User, AssetsPermissions.ViewAssets))
        {
            return Forbid();
        }

        // Only an asset of the ticket's account, or one no account owns, is linked to it.
        var asset = string.IsNullOrWhiteSpace(assetId) ? null : await _assets.FindByIdAsync(assetId.Trim(), cancellationToken);

        if (asset is null || !TicketAssetPanel.IsVisible(asset, ticket.GetOrCreate<TicketPart>().AccountId))
        {
            await _notifier.ErrorAsync(H["Choose an asset of the ticket's account."]);

            return Back(id);
        }

        var actor = TicketActor.User(User.FindFirstValue(ClaimTypes.NameIdentifier), User.Identity?.Name);
        var result = await _tickets.LinkAsync(id, new RecordRef(AssetsConstants.RecordKind, asset.ItemId), link ? TicketsCmdbConstants.LinkKinds.AffectsAsset : null, actor, cancellationToken);

        if (result.Succeeded)
        {
            await _notifier.SuccessAsync(link ? H["{0} is linked to the ticket.", asset.Name] : H["{0} is no longer linked to the ticket.", asset.Name]);
        }
        else
        {
            foreach (var error in result.Errors)
            {
                await _notifier.ErrorAsync(H["{0}", error]);
            }
        }

        return Back(id);
    }

    private RedirectToActionResult Back(string id)
        => RedirectToAction("Display", "Tickets", new { area = TicketsConstants.Features.Tickets, id });
}
