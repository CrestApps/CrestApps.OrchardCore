using System.Security.Claims;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.Parties.Services;
using CrestApps.OrchardCore.Waivers.Core.Services;
using CrestApps.OrchardCore.Waivers.Models;
using CrestApps.OrchardCore.Waivers.Services;
using CrestApps.OrchardCore.Waivers.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Localization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore;
using OrchardCore.DisplayManagement.Notify;

namespace CrestApps.OrchardCore.Waivers.Controllers;

/// <summary>
/// The pages where a signed-in person sees what they and the people in their care have signed, and signs, one
/// document after the other, what is still needed.
/// </summary>
[Authorize]
public sealed class MyWaiversController : Controller
{
    private readonly WaiverDocumentStore _documentStore;
    private readonly IWaiverSignatureService _signatureService;
    private readonly IWaiverComplianceService _complianceService;
    private readonly IPartyDirectory _partyDirectory;
    private readonly IAuthorizationService _authorizationService;
    private readonly INotifier _notifier;

    internal readonly IHtmlLocalizer H;
    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="MyWaiversController"/> class.
    /// </summary>
    public MyWaiversController(
        WaiverDocumentStore documentStore,
        IWaiverSignatureService signatureService,
        IWaiverComplianceService complianceService,
        IPartyDirectory partyDirectory,
        IAuthorizationService authorizationService,
        INotifier notifier,
        IHtmlLocalizer<MyWaiversController> htmlLocalizer,
        IStringLocalizer<MyWaiversController> stringLocalizer)
    {
        _documentStore = documentStore;
        _signatureService = signatureService;
        _complianceService = complianceService;
        _partyDirectory = partyDirectory;
        _authorizationService = authorizationService;
        _notifier = notifier;
        H = htmlLocalizer;
        S = stringLocalizer;
    }

    private string UserId
        => User.FindFirstValue(ClaimTypes.NameIdentifier);

    /// <summary>
    /// Shows where the signed-in user and each person in their care stand with the documents in use.
    /// </summary>
    [HttpGet("waivers")]
    public async Task<IActionResult> Index()
    {
        if (!await _authorizationService.AuthorizeAsync(User, WaiversPermissions.SignWaivers))
        {
            return Forbid();
        }

        var cancellationToken = HttpContext.RequestAborted;
        var people = new List<MyWaiversPerson>
        {
            new()
            {
                Party = new PartyRef(PartyKinds.User, UserId),
                Name = User.Identity?.Name,
                IsSelf = true,
                Compliance = await _complianceService.CheckAsync(new PartyRef(PartyKinds.User, UserId), cancellationToken: cancellationToken),
            },
        };

        foreach (var dependent in await _signatureService.GetDependentsAsync(UserId, cancellationToken))
        {
            var party = new PartyRef(WaiversConstants.DependentPartyKind, dependent.Id);
            var compliance = await _complianceService.CheckAsync(party, cancellationToken: cancellationToken);

            people.Add(new MyWaiversPerson
            {
                Party = party,
                Name = dependent.Name,
                Compliance = new WaiverCompliance
                {
                    Party = party,

                    // A guardian signs only the documents that may be signed for someone else.
                    Standings = compliance.Standings.Where(standing => standing.Document.AllowSigningOnBehalf).ToArray(),
                },
            });
        }

        return View(new MyWaiversViewModel
        {
            People = people,
            OnBehalfDocuments = (await _documentStore.ListActiveAsync(cancellationToken))
                .Where(document => document.CanBeSigned() && document.AllowSigningOnBehalf)
                .ToArray(),
        });
    }

    /// <summary>
    /// Shows a document to sign: the one asked for, or the first the person still needs of those asked for.
    /// </summary>
    /// <param name="documentId">The document to sign, or empty for the first one still needed.</param>
    /// <param name="for">The person to sign for, as <c>Kind:Id</c>; empty for the user.</param>
    /// <param name="documents">The documents needed, separated by commas; empty for every active document.</param>
    /// <param name="returnUrl">A local address to go back to once everything is signed.</param>
    [HttpGet("waivers/sign")]
    public async Task<IActionResult> Sign(string documentId, string @for, string documents, string returnUrl)
    {
        if (!await _authorizationService.AuthorizeAsync(User, WaiversPermissions.SignWaivers))
        {
            return Forbid();
        }

        var party = ParseParty(@for);

        if (!await _signatureService.CanSignForAsync(UserId, party, HttpContext.RequestAborted))
        {
            return Forbid();
        }

        if (string.IsNullOrWhiteSpace(documentId))
        {
            var next = await GetNextDocumentIdAsync(party, documents);

            if (next is null)
            {
                await _notifier.SuccessAsync(H["Everything needed is signed."]);

                return Done(returnUrl);
            }

            documentId = next;
        }

        var model = new SignWaiverViewModel
        {
            DocumentId = documentId,
            For = @for,
            Documents = documents,
            ReturnUrl = returnUrl,
        };

        if (!await PopulateAsync(model, party))
        {
            return NotFound();
        }

        model.VersionNumber = model.Version.Number;
        model.Method = model.Document.SignatureMethods.HasFlag(WaiverSignatureMethods.Typed)
            ? WaiverSignatureMethods.Typed
            : model.Document.SignatureMethods.HasFlag(WaiverSignatureMethods.Drawn) ? WaiverSignatureMethods.Drawn : WaiverSignatureMethods.Click;

        return View(model);
    }

    /// <summary>
    /// Records the signature, then shows the next document still needed or goes back.
    /// </summary>
    [HttpPost("waivers/sign")]
    [ActionName(nameof(Sign))]
    public async Task<IActionResult> SignPost(SignWaiverViewModel model)
    {
        if (!await _authorizationService.AuthorizeAsync(User, WaiversPermissions.SignWaivers))
        {
            return Forbid();
        }

        var party = ParseParty(model.For);

        if (!await _signatureService.CanSignForAsync(UserId, party, HttpContext.RequestAborted))
        {
            return Forbid();
        }

        if (!await PopulateAsync(model, party))
        {
            return NotFound();
        }

        if (!model.Agree)
        {
            ModelState.AddModelError(nameof(model.Agree), S["Confirm that you read and agree to the text."]);
        }

        if (ModelState.IsValid)
        {
            var self = party.Kind == PartyKinds.User && party.Id == UserId;
            var result = await _signatureService.SignAsync(new WaiverSignRequest
            {
                DocumentId = model.DocumentId,
                VersionNumber = model.VersionNumber,
                SignedFor = party,
                SignedForName = self ? null : model.SignedForName,
                SignerUserId = UserId,
                SignerName = model.SignerName,
                Relationship = self ? WaiverSignerRelationship.Self : model.Relationship,
                Method = model.Method,
                TypedSignature = model.TypedSignature,
                DrawnSignature = model.DrawnSignature,
                RemoteAddress = (await HttpContext.RequestServices.GetRequiredService<IClientIPAddressAccessor>().GetIPAddressAsync())?.ToString(),
                UserAgent = Request.Headers.UserAgent.ToString(),
            }, HttpContext.RequestAborted);

            if (result.Succeeded)
            {
                var signature = result.Signature;

                await _notifier.SuccessAsync(H["'{0}' is signed for {1}.", model.Document.Name, signature.SignedForName]);

                var next = await GetNextDocumentIdAsync(signature.SignedFor, model.Documents);

                if (next is not null && model.Document.ItemId != next)
                {
                    return Redirect(Url.Content(WaiverLinks.Sign(signature.SignedFor, SplitIds(model.Documents), model.ReturnUrl)));
                }

                return Done(model.ReturnUrl);
            }

            foreach (var error in result.Errors)
            {
                var key = error.MemberNames.FirstOrDefault() switch
                {
                    nameof(WaiverSignRequest.SignedFor) => nameof(SignWaiverViewModel.For),
                    { } name => name,
                    null => string.Empty,
                };

                ModelState.AddModelError(key, error.ErrorMessage);
            }

            // A text changed while the person read it: show the new version.
            model.VersionNumber = model.Version.Number;
        }

        return View(model);
    }

    private async Task<bool> PopulateAsync(SignWaiverViewModel model, PartyRef party)
    {
        var document = string.IsNullOrWhiteSpace(model.DocumentId)
            ? null
            : await _documentStore.FindByIdAsync(model.DocumentId, HttpContext.RequestAborted);

        if (document is null || !document.CanBeSigned())
        {
            return false;
        }

        var self = new PartyRef(PartyKinds.User, UserId);

        model.Document = document;
        model.Version = document.GetCurrentVersion();
        model.PersonFixed = !string.IsNullOrEmpty(model.For) && party != self;
        model.Dependents = await _signatureService.GetDependentsAsync(UserId, HttpContext.RequestAborted);

        // Someone new in the user's care has a kind and no id yet, and is signed for on their behalf too.
        if (party == self || string.IsNullOrEmpty(party.Kind))
        {
            model.OnBehalf = false;
        }
        else
        {
            model.OnBehalf = true;

            if (string.IsNullOrWhiteSpace(model.SignedForName) && !party.IsEmpty)
            {
                model.SignedForName = party.Kind == WaiversConstants.DependentPartyKind
                    ? model.Dependents.FirstOrDefault(dependent => dependent.Id == party.Id)?.Name
                    : await _partyDirectory.GetNameAsync(party, HttpContext.RequestAborted);
            }
        }

        if (!party.IsEmpty)
        {
            var compliance = await _complianceService.CheckAsync(party, [document.ItemId], HttpContext.RequestAborted);
            model.Standing = compliance.Standings.Count > 0 ? compliance.Standings[0] : null;
        }

        return true;
    }

    private async Task<string> GetNextDocumentIdAsync(PartyRef party, string documents)
    {
        // Someone new in the user's care has signed nothing yet, so every document is still needed.
        var compliance = await _complianceService.CheckAsync(party, SplitIds(documents), HttpContext.RequestAborted);
        var self = party.Kind == PartyKinds.User && party.Id == UserId;

        return compliance.Outstanding
            .Where(standing => self || standing.Document.AllowSigningOnBehalf)
            .Select(standing => standing.Document.ItemId)
            .FirstOrDefault();
    }

    private PartyRef ParseParty(string value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return new PartyRef(PartyKinds.User, UserId);
        }

        var text = value.Trim();

        // Someone new in the user's care: the kind with no id.
        if (text.Length == WaiversConstants.DependentPartyKind.Length + 1
            && text.StartsWith(WaiversConstants.DependentPartyKind, StringComparison.Ordinal)
            && text[^1] == ':')
        {
            return new PartyRef(WaiversConstants.DependentPartyKind, null);
        }

        return PartyRef.TryParse(text, out var party) ? party : default;
    }

    private static string[] SplitIds(string documents)
        => string.IsNullOrWhiteSpace(documents)
            ? []
            : documents.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    private IActionResult Done(string returnUrl)
        => !string.IsNullOrEmpty(returnUrl) && Url.IsLocalUrl(returnUrl)
            ? LocalRedirect(returnUrl)
            : Redirect(Url.Content(WaiversConstants.MyWaiversPath));
}
