using System.Security.Claims;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.Users;
using CrestApps.OrchardCore.Waivers.Core.Services;
using CrestApps.OrchardCore.Waivers.Models;
using CrestApps.OrchardCore.Waivers.Services;
using CrestApps.OrchardCore.Waivers.SigningLinks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Localization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.Admin;
using OrchardCore.DisplayManagement;
using OrchardCore.DisplayManagement.ModelBinding;
using OrchardCore.DisplayManagement.Notify;
using OrchardCore.Modules;
using OrchardCore.Users;

namespace CrestApps.OrchardCore.Waivers.Controllers;

/// <summary>
/// Sends a waiver to a person as a single-use signing link (Signatures): they sign it without an account, and the
/// signature is recorded for the person or record chosen here.
/// </summary>
[Admin]
[Feature(WaiversConstants.Features.SigningLinks)]
public sealed class WaiverSigningLinksController : Controller
{
    private readonly WaiverDocumentStore _documentStore;
    private readonly IWaiverSigningLinkService _links;
    private readonly IDisplayManager<RequestWaiverSignatureViewModel> _displayManager;
    private readonly IUpdateModelAccessor _updateModelAccessor;
    private readonly IAuthorizationService _authorizationService;
    private readonly INotifier _notifier;

    internal readonly IHtmlLocalizer H;
    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="WaiverSigningLinksController"/> class.
    /// </summary>
    public WaiverSigningLinksController(
        WaiverDocumentStore documentStore,
        IWaiverSigningLinkService links,
        IDisplayManager<RequestWaiverSignatureViewModel> displayManager,
        IUpdateModelAccessor updateModelAccessor,
        IAuthorizationService authorizationService,
        INotifier notifier,
        IHtmlLocalizer<WaiverSigningLinksController> htmlLocalizer,
        IStringLocalizer<WaiverSigningLinksController> stringLocalizer)
    {
        _documentStore = documentStore;
        _links = links;
        _displayManager = displayManager;
        _updateModelAccessor = updateModelAccessor;
        _authorizationService = authorizationService;
        _notifier = notifier;
        H = htmlLocalizer;
        S = stringLocalizer;
    }

    /// <summary>
    /// Shows the form that sends a waiver as a signing link.
    /// </summary>
    [Admin("waivers/{id}/request-signature", "WaiversRequestSignature")]
    public async Task<IActionResult> RequestSignature(string id)
    {
        if (!await _authorizationService.AuthorizeAsync(User, WaiversPermissions.ManageWaiverSignatures))
        {
            return Forbid();
        }

        var document = await FindSignableAsync(id);

        if (document is null)
        {
            return NotFound();
        }

        var model = new RequestWaiverSignatureViewModel
        {
            Document = document,
        };

        model.Editor = await _displayManager.BuildEditorAsync(model, _updateModelAccessor.ModelUpdater, isNew: true);

        return View(model);
    }

    /// <summary>
    /// Sends a waiver as a signing link.
    /// </summary>
    [HttpPost]
    [ActionName(nameof(RequestSignature))]
    [Admin("waivers/{id}/request-signature", "WaiversRequestSignature")]
    public async Task<IActionResult> RequestSignaturePost(string id)
    {
        if (!await _authorizationService.AuthorizeAsync(User, WaiversPermissions.ManageWaiverSignatures))
        {
            return Forbid();
        }

        var document = await FindSignableAsync(id);

        if (document is null)
        {
            return NotFound();
        }

        var model = new RequestWaiverSignatureViewModel
        {
            Document = document,
        };

        model.Editor = await _displayManager.UpdateEditorAsync(model, _updateModelAccessor.ModelUpdater, isNew: true);

        if (!PartyRef.TryParse(model.SignedFor, out var party) || party.IsEmpty)
        {
            ModelState.AddModelError(nameof(model.SignedFor), S["Choose who the signature is for."]);
        }

        if (!Enum.IsDefined(model.Relationship))
        {
            ModelState.AddModelError(nameof(model.Relationship), S["Choose who the signer is to them."]);
        }
        else if (model.Relationship != WaiverSignerRelationship.Self && !document.AllowSigningOnBehalf)
        {
            ModelState.AddModelError(nameof(model.Relationship), S["Each person signs this waiver for themself."]);
        }

        if (!ModelState.IsValid)
        {
            return View(model);
        }

        var result = await _links.CreateAsync(new WaiverSigningLinkCreate
        {
            DocumentId = document.ItemId,
            SignedFor = party,
            Relationship = model.Relationship,
            SignerName = model.SignerName,
            SignerEmail = model.SignerEmail,
            Message = model.Message,
            SendEmail = !string.IsNullOrWhiteSpace(model.SignerEmail),
            RequestedByUserId = User.FindFirstValue(ClaimTypes.NameIdentifier),
            RequestedByName = User.Identity?.Name,
        }, HttpContext.RequestAborted);

        if (!result.Succeeded)
        {
            foreach (var error in result.Errors)
            {
                ModelState.AddModelError(string.Empty, error);
            }

            return View(model);
        }

        if (result.EmailSent)
        {
            await _notifier.SuccessAsync(H["The signing link for {0} was sent to {1}.", document.Name, result.Request.Signer.Email]);

            return RedirectToAction("Index", "Waivers");
        }

        return View("Sent", new WaiverSigningLinkSentViewModel
        {
            Document = document,
            Request = result.Request,
            SignUrl = result.SignUrl,
        });
    }

    private async Task<WaiverDocument> FindSignableAsync(string id)
    {
        var document = string.IsNullOrWhiteSpace(id) ? null : await _documentStore.FindByIdAsync(id, HttpContext.RequestAborted);

        return document is not null && document.CanBeSigned() ? document : null;
    }
}
