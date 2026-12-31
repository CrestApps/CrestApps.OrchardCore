using System.Security.Claims;
using CrestApps.OrchardCore.AgenticCommerce.Core.Models;
using CrestApps.OrchardCore.AgenticCommerce.Core.Services;
using CrestApps.OrchardCore.AgenticCommerce.Services;
using CrestApps.OrchardCore.AgenticCommerce.Ucp;
using CrestApps.OrchardCore.AgenticCommerce.ViewModels;
using CrestApps.OrchardCore.Checkout;
using CrestApps.OrchardCore.Checkout.Core.Services;
using CrestApps.OrchardCore.Checkout.Services;
using CrestApps.OrchardCore.Core.Services;
using CrestApps.OrchardCore.Orders.Core.Services;
using CrestApps.OrchardCore.Throttling;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Locking.Distributed;
using YesSql;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.AgenticCommerce.Controllers;

/// <summary>
/// Opens an agent checkout in the store's own checkout, in the buyer's browser, when the agent can't finish it: the
/// buyer approves a payment their bank asked about, or gives details the agent can't.
/// </summary>
public sealed class AgentHandoffController : Controller
{
    private static readonly TimeSpan _lockTimeout = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan _lockExpiration = TimeSpan.FromMinutes(1);

    private readonly AgentSiteUrls _urls;
    private readonly IAgentCheckoutStore _checkouts;
    private readonly ICheckoutSessionStore _sessions;
    private readonly IOrderStore _orders;
    private readonly GuestSessionTokenManager _guestTokens;
    private readonly ICheckoutEngine _engine;
    private readonly IAttemptLimiter _limiter;
    private readonly ISession _session;
    private readonly IDistributedLock _locks;

    /// <summary>
    /// Initializes a new instance of the <see cref="AgentHandoffController"/> class.
    /// </summary>
    /// <param name="urls">The agent addresses.</param>
    /// <param name="checkouts">The agent checkout store.</param>
    /// <param name="sessions">The store checkout store.</param>
    /// <param name="orders">The order store.</param>
    /// <param name="guestTokens">The guest session tokens.</param>
    /// <param name="engine">The checkout engine.</param>
    /// <param name="limiter">The attempt limiter, which limits how often an anonymous link asks the provider.</param>
    /// <param name="session">The unit of work.</param>
    /// <param name="locks">The distributed lock.</param>
    public AgentHandoffController(
        AgentSiteUrls urls,
        IAgentCheckoutStore checkouts,
        ICheckoutSessionStore sessions,
        IOrderStore orders,
        GuestSessionTokenManager guestTokens,
        ICheckoutEngine engine,
        IAttemptLimiter limiter,
        ISession session,
        IDistributedLock locks)
    {
        _session = session;
        _locks = locks;
        _limiter = limiter;
        _urls = urls;
        _checkouts = checkouts;
        _sessions = sessions;
        _orders = orders;
        _guestTokens = guestTokens;
        _engine = engine;
    }

    /// <summary>
    /// Opens the checkout's next step in the browser it was given to. A checkout no browser was given yet is not given on
    /// a GET, which a link preview or a mail scanner sends on its own: the page asks the buyer to continue, and that post
    /// gives it (<see cref="ContinuePost"/>). Opened with <c>ec_version</c> by a platform that may embed it, shows the UCP
    /// embedded checkout page.
    /// </summary>
    /// <param name="token">The signed hand-off token.</param>
    [AllowAnonymous]
    [HttpGet(AgentSiteUrls.HandoffPath + "/{token}", Name = "AgentCheckoutHandoff")]
    public Task<IActionResult> Continue(string token)
        => OpenAsync(token, claim: false);

    /// <summary>
    /// Gives the browser the checkout when no browser was given it yet, then opens its next step.
    /// </summary>
    /// <param name="token">The signed hand-off token.</param>
    [AllowAnonymous]
    [HttpPost(AgentSiteUrls.HandoffPath + "/{token}")]
    [ActionName(nameof(Continue))]
    [ValidateAntiForgeryToken]
    public Task<IActionResult> ContinuePost(string token)
        => OpenAsync(token, claim: true);

    private async Task<IActionResult> OpenAsync(string token, bool claim)
    {
        if (_urls.ReadHandoffToken(token) is not { } checkoutId)
        {
            return NotFound();
        }

        // A platform that opens the link with ec_version shows the checkout inside its own page (UCP embedded checkout).
        // When the checkout can't be embedded, the buyer gets the ordinary hand-off.
        var embedded = Request.Query.ContainsKey(UcpConstants.Embedded.VersionParameter)
            ? HttpContext.RequestServices.GetService<EmbeddedCheckoutService>()
            : null;

        // Given only by the buyer's own post, so a link preview that fetches the link first doesn't take the checkout. A
        // platform embedding the checkout opens it in its own frame, where the signed link authorizes it, as before; but a
        // GET with ec_version whose checkout can't be embedded falls back to the ordinary hand-off, and so to the post
        // (review 4). What is read after that decides what this browser sees.
        var framed = !claim &&
            embedded is not null &&
            await _checkouts.FindByIdAsync(checkoutId, HttpContext.RequestAborted) is { } offered &&
            await embedded.CanEmbedAsync(HttpContext, offered);

        if (claim || framed)
        {
            await ClaimAsync(checkoutId, toAccount: claim);
        }

        if (await FindAsync(checkoutId) is not var (checkout, session))
        {
            return NotFound();
        }

        // Not given yet, or the agent's call holds it right now. The page that asks to continue can't be shown in a frame,
        // which opens the same address again instead: each try waits for the lock, which runs out long before a browser
        // stops following redirects.
        if (IsClaimable(checkout, session))
        {
            if (framed)
            {
                return LocalRedirect(Request.PathBase + Request.Path + Request.QueryString);
            }

            // A guest's browser gets its token with this page, and Continue saves it. Pressed twice, Continue then comes from
            // the same browser both times, also when it dropped the first answer. Until it is saved, the token opens nothing.
            if (User.Identity?.IsAuthenticated != true && _guestTokens.GetHash(CheckoutSessionStore.GuestTokenScope, session.SessionId) is null)
            {
                _guestTokens.Issue(CheckoutSessionStore.GuestTokenScope, session.SessionId);
            }

            return View("Claim");
        }

        // One that replaced a guest's checkout goes on in the browser that has the token of the one before.
        _guestTokens.CarryOver(CheckoutSessionStore.GuestTokenScope, session.SessionId, session.GuestTokenHash);

        // Opened again in a browser the checkout wasn't given to, such as the buyer's phone after they paid on their laptop,
        // the checkout and its confirmation would answer 404 there. That browser is told where the order stands and how to
        // see it, and nothing of the order itself: whoever holds the link could be reading.
        if (await _sessions.GetAsync(session.SessionId, session.Status, HttpContext.RequestAborted) is null)
        {
            // Completing is idempotent and shows nothing, so a buyer back from their bank in another browser is told the
            // order was placed rather than that it is still open.
            var placed = session.Status == CheckoutSessionStatus.Completed ||
                (session.Status is CheckoutSessionStatus.AwaitingProvider or CheckoutSessionStatus.PaymentPending &&
                await TryCompleteAsync(session.SessionId));

            return View("Elsewhere", new AgentHandoffElsewhereViewModel { Placed = placed });
        }

        if (embedded is not null && await embedded.StartAsync(HttpContext, checkout, session, token) is { } model)
        {
            return View("EmbeddedCheckout", model);
        }

        // A buyer back from their bank's approval may find the payment settled while the provider's confirmation is still
        // on its way: the checkout is completed now, from the provider's answer, so they see their confirmation rather
        // than the checkout's first step. Completing is idempotent, so a webhook arriving at the same time pays nothing twice.
        if (session.Status is CheckoutSessionStatus.AwaitingProvider or CheckoutSessionStatus.PaymentPending &&
            await TryCompleteAsync(session.SessionId))
        {
            return RedirectToRoute(CheckoutConstants.RouteNames.Confirmation, new { sessionId = session.SessionId });
        }

        // A checkout already paid shows its confirmation, which is the buyer's now too.
        return session.Status == CheckoutSessionStatus.Completed
            ? RedirectToRoute(CheckoutConstants.RouteNames.Confirmation, new { sessionId = session.SessionId })
            : RedirectToRoute(CheckoutConstants.RouteNames.Step, new { sessionId = session.SessionId });
    }

    // The checkout goes to the browser the agent sends the buyer to, the way the store gives out a new checkout: to the
    // signed-in user, or to a guest who holds its token. It is given once: the link opened again, by anyone who got hold of
    // it, doesn't hand the checkout over a second time. A checkout made for a linked buyer stays theirs. A guest who signed in
    // since can take one that replaced theirs to their account, in the browser that has its token.
    private bool IsClaimable(AgentCheckout checkout, CheckoutSession session)
        => (string.IsNullOrEmpty(session.OwnerId) && string.IsNullOrEmpty(session.GuestTokenHash)) ||
            session.OwnerId?.StartsWith(AgentPrincipal.OwnerPrefix, StringComparison.Ordinal) == true ||
            (User.Identity?.IsAuthenticated == true &&
                string.IsNullOrEmpty(session.OwnerId) &&
                !string.IsNullOrEmpty(checkout.BuyersCheckoutSessionId) &&
                _guestTokens.CarryOver(CheckoutSessionStore.GuestTokenScope, session.SessionId, session.GuestTokenHash));

    // Whether a load of the frame gave the checkout to a guest, who isn't paying yet. A platform's page can load its frame
    // twice in a row: both loads of a guest find the checkout free, and the one that waited gets it, as its answer is sent
    // last. What a guest took with Continue stays theirs.
    private static bool IsAGuestsFrame(AgentCheckout checkout, CheckoutSession session)
        => checkout.FramedCheckoutSessionId == session.SessionId &&
            session.Status == CheckoutSessionStatus.Pending &&
            string.IsNullOrEmpty(session.OwnerId) &&
            !string.IsNullOrEmpty(session.GuestTokenHash);

    private async Task<(AgentCheckout Checkout, CheckoutSession Session)?> FindAsync(string checkoutId)
        => await _checkouts.FindByIdAsync(checkoutId, HttpContext.RequestAborted) is { CheckoutSessionId.Length: > 0 } checkout &&
            await _sessions.GetAsync(checkout.CheckoutSessionId, HttpContext.RequestAborted) is { } session
                ? (checkout, session)
                : null;

    // Gives the checkout to this browser, and its order to the account of a signed-in shopper who pressed Continue. Does
    // nothing when it isn't to be given, or when something else changes it right now. The agent's calls change it under the
    // same lock, so it is read, given and saved inside it, as a whole.
    private async Task ClaimAsync(string checkoutId, bool toAccount)
    {
        string free = null;

        if (!toAccount)
        {
            // A frame of a checkout that was given before takes nothing, so it waits for nobody and holds nothing up.
            if (await FindAsync(checkoutId) is not { } seen || !IsClaimable(seen.Checkout, seen.Session))
            {
                return;
            }

            free = seen.Session.SessionId;
        }

        var userId = User.Identity?.IsAuthenticated == true ? User.FindFirstValue(ClaimTypes.NameIdentifier) : null;
        var (locker, locked) = await _locks.TryAcquireLockAsync(AgentCheckoutService.GetLockKey(checkoutId), _lockTimeout, _lockExpiration);

        if (!locked)
        {
            return;
        }

        // A frame keeps the lock until its answer is sent, so the server sends the answer of a load that waited, with the token
        // that counts, after the other one's. A slow connection can still turn them around.
        if (!toAccount)
        {
            Response.RegisterForDisposeAsync(locker);
            locker = null;
        }

        await using (locker)
        {
            // What this request read before it had the lock may have changed since.
            await _session.ResetAsync();

            if (await FindAsync(checkoutId) is not var (checkout, session) ||
                !(IsClaimable(checkout, session) || (userId is null && session.SessionId == free && IsAGuestsFrame(checkout, session))))
            {
                return;
            }

            session.OwnerId = userId;
            session.GuestTokenHash = userId is null
                ? _guestTokens.GetHash(CheckoutSessionStore.GuestTokenScope, session.SessionId) ?? _guestTokens.Issue(CheckoutSessionStore.GuestTokenScope, session.SessionId)
                : null;

            try
            {
                await _sessions.SaveAsync(session, HttpContext.RequestAborted);

                // Saved only when it changes and can matter: the page of a load before this one, or the platform's call that paid,
                // may still be working on the agent checkout.
                if (!toAccount &&
                    userId is null &&
                    session.Status == CheckoutSessionStatus.Pending &&
                    checkout.FramedCheckoutSessionId != session.SessionId)
                {
                    checkout.FramedCheckoutSessionId = session.SessionId;

                    await _checkouts.UpdateAsync(checkout, HttpContext.RequestAborted);
                }

                // A shopper who is signed in buys with their account, as in the store's own checkout. An order that has a
                // user keeps them, and one that is paid, or being paid, is left to the store's own check of the buyer's
                // email address. The agent checkout is for them too, so a store checkout that replaces this one is theirs, with
                // its order. Once it is paid none does, and the platform's call may still be working on the agent checkout.
                if (toAccount && userId is not null && session.Status != CheckoutSessionStatus.Completed)
                {
                    checkout.UserId = userId;

                    await _checkouts.UpdateAsync(checkout, HttpContext.RequestAborted);

                    if (session.Status == CheckoutSessionStatus.Pending &&
                        await _orders.FindByIdAsync(checkout.OrderId, HttpContext.RequestAborted) is { UserId: null or "" } order)
                    {
                        order.UserId = userId;

                        await _orders.UpdateAsync(order, HttpContext.RequestAborted);
                    }
                }

                await _session.SaveChangesAsync(HttpContext.RequestAborted);
            }
            catch (ConcurrencyException)
            {
                await _session.ResetAsync();
            }
        }
    }

    // Completing asks the payment provider, and the link is anonymous: whoever holds it is held to the limit a checkout's
    // status polls have, counted per checkout, and past it the page shows the checkout as it stands.
    private async Task<bool> TryCompleteAsync(string sessionId)
        => (await _limiter.AcquireAsync(CheckoutConstants.AttemptPolicies.PaymentStatus, "agent-handoff:" + sessionId, HttpContext.RequestAborted)).Allowed &&
            (await _engine.TryCompleteAsync(sessionId, HttpContext.RequestAborted)).IsCompleted;
}
