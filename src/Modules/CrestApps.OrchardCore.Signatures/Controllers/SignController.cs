using System.Security.Claims;
using CrestApps.OrchardCore.Signatures.Core.Services;
using CrestApps.OrchardCore.Signatures.Models;
using CrestApps.OrchardCore.Signatures.Services;
using CrestApps.OrchardCore.Signatures.ViewModels;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore;
using OrchardCore.Users;

namespace CrestApps.OrchardCore.Signatures.Controllers;

/// <summary>
/// The public signing page a signing link opens. No sign-in is needed: the link is the key, and it works once. The page
/// shows the document and the consent text, takes a drawn, typed or click-to-accept signature, and says what happened
/// when the link was used, declined, revoked, replaced or expired, or is for someone else. The address of the link holds
/// its token; the page it opens doesn't (<see cref="SigningLinkCookies"/>).
/// </summary>
public sealed class SignController : Controller
{
    // More than the longest reason that is kept needs, also when the form writes every character as nine.
    private const int MaxFormValueLength = 32 * 1024;

    private readonly ISignatureRequestService _requests;
    private readonly SignatureLinkTokens _tokens;
    private readonly IClientIPAddressAccessor _clientIPAddressAccessor;

    /// <summary>
    /// Initializes a new instance of the <see cref="SignController"/> class.
    /// </summary>
    /// <param name="requests">The signature request service.</param>
    /// <param name="tokens">The reader of the links' tokens.</param>
    /// <param name="clientIPAddressAccessor">Orchard Core's accessor of the visitor's address, which sees through a reverse proxy.</param>
    public SignController(
        ISignatureRequestService requests,
        SignatureLinkTokens tokens,
        IClientIPAddressAccessor clientIPAddressAccessor)
    {
        _requests = requests;
        _tokens = tokens;
        _clientIPAddressAccessor = clientIPAddressAccessor;
    }

    /// <summary>
    /// Opens a signing link: keeps its token in a cookie only the server reads, and sends the person to the signing page,
    /// whose address doesn't hold the token.
    /// </summary>
    /// <param name="token">The link's token.</param>
    /// <returns>A redirect to the signing page, or the page that says the link is not valid.</returns>
    [HttpGet]
    public IActionResult Index(string token)
    {
        if (!_tokens.TryRead(token, out _, out _))
        {
            return Page(link: null, request: null, SignatureLinkState.Invalid, new SignPageViewModel(), notMe: false);
        }

        SetPrivateHeaders();

        return RedirectToDocument(SigningLinkCookies.Keep(HttpContext, token));
    }

    /// <summary>
    /// Shows the document of a link opened in this browser and the signature form, or what happened to the request.
    /// </summary>
    /// <param name="link">The name of the link.</param>
    /// <param name="notMe">Whether the person said they are not the signer.</param>
    /// <returns>The page.</returns>
    [HttpGet]
    public async Task<IActionResult> Document(string link, bool notMe = false)
    {
        var token = SigningLinkCookies.Read(HttpContext, link);

        if (token is null)
        {
            return OpenAgain();
        }

        var opened = await _requests.OpenAsync(token, await GetVisitorAsync(), HttpContext.RequestAborted);
        var model = new SignPageViewModel
        {
            SignerName = opened.Request?.Signer.Name,
            Method = DefaultMethod(opened.Request),
        };

        // The time to read the document starts again.
        SigningLinkCookies.Keep(HttpContext, token);

        return Page(link, opened.Request, opened.State, model, notMe && opened.State == SignatureLinkState.Open);
    }

    /// <summary>
    /// Signs the document of a link opened in this browser.
    /// </summary>
    /// <param name="link">The name of the link.</param>
    /// <param name="model">What the person gave.</param>
    /// <returns>The page.</returns>
    [HttpPost]
    [ActionName(nameof(Document))]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> DocumentPost(string link, SignPageViewModel model)
    {
        ArgumentNullException.ThrowIfNull(model);

        var token = SigningLinkCookies.Read(HttpContext, link);

        if (token is null)
        {
            return OpenAgain();
        }

        var visitor = await GetVisitorAsync() ?? new SignatureSubmission();

        visitor.Method = model.Method;
        visitor.SignerName = model.SignerName;
        visitor.TypedName = model.TypedName;
        visitor.DrawnImage = model.DrawnImage;
        visitor.Agreed = model.Agree;
        visitor.RemoteAddress = (await _clientIPAddressAccessor.GetIPAddressAsync())?.ToString();
        visitor.UserAgent = Request.Headers.UserAgent.ToString();

        var result = await _requests.SignAsync(token, visitor, HttpContext.RequestAborted);

        if (result.Succeeded)
        {
            return RedirectToDocument(link);
        }

        if (result.LinkState is SignatureLinkState.Open)
        {
            foreach (var error in result.Errors)
            {
                // The page names its fields as the submission does.
                ModelState.AddModelError(result.GetMemberName(error), error);
            }
        }

        return Page(link, result.Request, result.LinkState, model, notMe: false);
    }

    /// <summary>
    /// Declines to sign the document of a link opened in this browser.
    /// </summary>
    /// <param name="link">The name of the link.</param>
    /// <param name="declineReason">Why the person declines, if they say.</param>
    /// <returns>The page.</returns>
    [HttpPost]
    [ValidateAntiForgeryToken]
    [RequestFormLimits(ValueLengthLimit = MaxFormValueLength)]
    public async Task<IActionResult> Decline(string link, string declineReason)
    {
        var token = SigningLinkCookies.Read(HttpContext, link);

        if (token is null)
        {
            return OpenAgain();
        }

        var result = await _requests.DeclineAsync(token, declineReason, await GetVisitorAsync(), HttpContext.RequestAborted);

        if (result.Succeeded)
        {
            return RedirectToDocument(link);
        }

        // The link still works, so the page says why declining failed; otherwise it says what became of the link.
        if (result.LinkState is SignatureLinkState.Open)
        {
            foreach (var error in result.Errors)
            {
                ModelState.AddModelError(string.Empty, error);
            }
        }

        var model = new SignPageViewModel
        {
            SignerName = result.Request?.Signer.Name,
            Method = DefaultMethod(result.Request),
            DeclineReason = declineReason,
        };

        return Page(link, result.Request, result.LinkState, model, notMe: false);
    }

    /// <summary>
    /// Downloads the signed copy, the certificate PDF, of the document of a link opened in this browser, once it is signed.
    /// </summary>
    /// <param name="link">The name of the link.</param>
    /// <returns>The PDF.</returns>
    [HttpGet]
    public async Task<IActionResult> SignedCopy(string link)
    {
        SetPrivateHeaders();

        var opened = await _requests.OpenAsync(SigningLinkCookies.Read(HttpContext, link), await GetVisitorAsync(), HttpContext.RequestAborted);

        // A copy that can't be made isn't tried here, or each visit would look through every font of the server. The
        // background task and Try again now on the request's page make it.
        if (opened.State != SignatureLinkState.Signed || !opened.Request.HasSignedCopy())
        {
            return NotFound();
        }

        var certificate = await HttpContext.RequestServices.GetRequiredService<ISignatureCertificateService>().GetAsync(opened.Request, HttpContext.RequestAborted);

        return certificate is null
            ? NotFound()
            : File(certificate.Content, "application/pdf", certificate.FileName);
    }

    private RedirectToRouteResult RedirectToDocument(string link)
        => RedirectToRoute(SignaturesConstants.RouteNames.Document, new { link });

    // The page was opened in another browser, or too long ago: the link in the e-mail opens it again.
    private ViewResult OpenAgain()
        => Page(link: null, request: null, SignatureLinkState.Invalid, new SignPageViewModel { MustOpenAgain = true }, notMe: false);

    private ViewResult Page(string link, SignatureRequest request, SignatureLinkState state, SignPageViewModel model, bool notMe)
    {
        model.Link = link;
        model.Request = request;
        model.State = state;
        model.NotMe = notMe;
        model.HasSignedCopy = state == SignatureLinkState.Signed && request?.HasSignedCopy() == true;

        SetPrivateHeaders();

        return View(nameof(Index), model);
    }

    // A signing page and its signed copy are never cached or indexed: they hold a document meant for one person. The
    // address is never sent on: the address that opens a link holds its token.
    private void SetPrivateHeaders()
    {
        Response.Headers.CacheControl = "no-store";
        Response.Headers["X-Robots-Tag"] = "noindex, nofollow";
        Response.Headers["Referrer-Policy"] = "no-referrer";
    }

    private static AssentMethod DefaultMethod(SignatureRequest request)
    {
        var methods = request?.Methods ?? AssentMethod.All;

        // Typing works everywhere, with or without script, so it is the way the page starts with when it is allowed.
        return methods.HasFlag(AssentMethod.Typed)
            ? AssentMethod.Typed
            : methods.HasFlag(AssentMethod.Drawn) ? AssentMethod.Drawn : AssentMethod.Click;
    }

    private async Task<SignatureSubmission> GetVisitorAsync()
    {
        if (User.Identity?.IsAuthenticated != true)
        {
            return null;
        }

        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        var userManager = HttpContext.RequestServices.GetService<UserManager<IUser>>();
        var user = userManager is null ? null : await userManager.GetUserAsync(User);

        return new SignatureSubmission
        {
            UserId = userId,
            UserEmail = user is null ? null : await userManager.GetEmailAsync(user),
        };
    }
}
