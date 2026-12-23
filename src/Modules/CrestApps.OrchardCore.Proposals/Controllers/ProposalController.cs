using System.Security.Claims;
using CrestApps.OrchardCore.Invoicing;
using CrestApps.OrchardCore.Invoicing.Core.Services;
using CrestApps.OrchardCore.Invoicing.Services;
using CrestApps.OrchardCore.Proposals.Models;
using CrestApps.OrchardCore.Proposals.Services;
using CrestApps.OrchardCore.Proposals.ViewModels;
using CrestApps.OrchardCore.Signatures.Models;
using CrestApps.OrchardCore.Signatures.Services;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore;
using OrchardCore.RateLimits;
using OrchardCore.Users;

namespace CrestApps.OrchardCore.Proposals.Controllers;

/// <summary>
/// The page behind the link of a proposal, where the client reads and signs it. The link is the key: whoever has it reads
/// the proposal, and nobody else does.
/// </summary>
[RateLimitGroup(InvoicingConstants.EstimatePublicRateLimitGroup)]
public sealed class ProposalController : Controller
{
    private readonly EstimateShareLinkService _links;
    private readonly IServiceProvider _services;

    /// <summary>
    /// Initializes a new instance of the <see cref="ProposalController"/> class.
    /// </summary>
    public ProposalController(EstimateShareLinkService links, IServiceProvider services)
    {
        _links = links;
        _services = services;
    }

    private ProposalSigningService Signing
        => _services.GetRequiredService<ProposalSigningService>();

    /// <summary>
    /// Shows the proposal.
    /// </summary>
    [HttpGet("proposals/view/{token}", Name = ProposalsConstants.RouteNames.View)]
    public async Task<IActionResult> Index(string token)
    {
        var page = await OpenAsync(token);

        return Page(token, page, NewModel(page));
    }

    /// <summary>
    /// Signs what waits for a signature.
    /// </summary>
    [HttpPost("proposals/sign/{token}", Name = ProposalsConstants.RouteNames.Sign)]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Sign(string token, ProposalPageViewModel model)
    {
        ArgumentNullException.ThrowIfNull(model);

        if (_links.GetEstimateId(token) is not { Length: > 0 } estimateId)
        {
            return Page(token, new ProposalPage(), model);
        }

        var page = await Signing.SignAsync(estimateId, new ProposalAnswer
        {
            RequestId = model.RequestId,
            WaiverRequestId = model.WaiverRequestId,
            Method = model.Method,
            SignerName = model.SignerName,
            TypedName = model.TypedName,
            DrawnImage = model.DrawnImage,
            AgreesToProposal = model.AgreesToProposal,
            AgreesToWaiver = model.AgreesToWaiver,
            RemoteAddress = (await _services.GetRequiredService<IClientIPAddressAccessor>().GetIPAddressAsync())?.ToString(),
            UserAgent = Request.Headers.UserAgent.ToString(),
        }, await GetVisitorAsync(), HttpContext.RequestAborted);

        if (page.State == ProposalPageState.Open)
        {
            foreach (var (field, message) in page.Errors)
            {
                ModelState.AddModelError(field, message);
            }

            return Page(token, page, model);
        }

        if (page.State == ProposalPageState.Signed)
        {
            // What fails here is kept and tried again by itself: the client signed, and that is all they have to do.
            await _services.GetRequiredService<IProposalConversionService>().ConvertAsync(estimateId, CancellationToken.None);
        }

        return RedirectToRoute(ProposalsConstants.RouteNames.View, new { token });
    }

    /// <summary>
    /// Declines the proposal.
    /// </summary>
    [HttpPost("proposals/decline/{token}", Name = ProposalsConstants.RouteNames.Decline)]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Decline(string token, string declineReason)
    {
        var page = await OpenAsync(token);

        if (page.State != ProposalPageState.Open || page.IsProposalSigned)
        {
            return RedirectToRoute(ProposalsConstants.RouteNames.View, new { token });
        }

        var reason = declineReason?.Trim();
        var result = await _services.GetRequiredService<IEstimateCommandService>().DeclineAsync(
            page.Estimate.ItemId,
            reason is { Length: > 2000 } ? reason[..2000] : reason,
            HttpContext.RequestAborted);

        if (result.Succeeded)
        {
            return RedirectToRoute(ProposalsConstants.RouteNames.View, new { token });
        }

        foreach (var error in result.Errors)
        {
            ModelState.AddModelError(string.Empty, error);
        }

        var model = NewModel(page);
        model.DeclineReason = declineReason;

        return Page(token, page, model);
    }

    /// <summary>
    /// Downloads the signed copy of the proposal, or of the master agreement signed with it.
    /// </summary>
    [HttpGet("proposals/signed/{token}/{document?}", Name = ProposalsConstants.RouteNames.SignedCopy)]
    public async Task<IActionResult> SignedCopy(string token, string document = null)
    {
        SetPrivateHeaders();

        var page = await OpenAsync(token);
        var request = string.Equals(document, "agreement", StringComparison.Ordinal) ? page.Waiver : page.Proposal;

        if (request?.HasSignedCopy() != true || await _services.GetRequiredService<ISignatureCertificateService>().GetAsync(request, HttpContext.RequestAborted) is not { } copy)
        {
            return NotFound();
        }

        return File(copy.Content, "application/pdf", copy.FileName);
    }

    private async Task<ProposalPage> OpenAsync(string token)
        => _links.GetEstimateId(token) is { Length: > 0 } estimateId
            ? await Signing.OpenAsync(estimateId, await GetVisitorAsync(), HttpContext.RequestAborted)
            : new ProposalPage();

    private static ProposalPageViewModel NewModel(ProposalPage page)
        => new()
        {
            SignerName = page.Proposal?.Signer.Name,
            // Typing works everywhere, with or without script.
            Method = page.Methods.HasFlag(AssentMethod.Typed) ? AssentMethod.Typed : AssentMethod.Drawn,
        };

    private ViewResult Page(string token, ProposalPage page, ProposalPageViewModel model)
    {
        model.Token = token;
        model.Page = page;

        // The page always asks for what waits now, never for what an older form posted.
        ModelState.Remove(nameof(model.RequestId));
        ModelState.Remove(nameof(model.WaiverRequestId));
        model.RequestId = page.Proposal?.ItemId;
        model.WaiverRequestId = page.Waiver?.ItemId;
        SetPrivateHeaders();

        return View("Index", model);
    }

    // Never cached or indexed, and the address, which holds the key, is never sent on.
    private void SetPrivateHeaders()
    {
        Response.Headers.CacheControl = "no-store";
        Response.Headers["X-Robots-Tag"] = "noindex, nofollow";
        Response.Headers["Referrer-Policy"] = "no-referrer";
    }

    private async Task<SignatureSubmission> GetVisitorAsync()
    {
        if (User.Identity?.IsAuthenticated != true)
        {
            return null;
        }

        var userManager = _services.GetService<UserManager<IUser>>();
        var user = userManager is null ? null : await userManager.GetUserAsync(User);

        return new SignatureSubmission
        {
            UserId = User.FindFirstValue(ClaimTypes.NameIdentifier),
            UserEmail = user is null ? null : await userManager.GetEmailAsync(user),
        };
    }
}
