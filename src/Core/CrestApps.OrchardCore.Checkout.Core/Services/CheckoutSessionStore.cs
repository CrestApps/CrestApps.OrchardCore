using System.Security.Claims;
using CrestApps.OrchardCore.Checkout.Core.Models;
using CrestApps.OrchardCore.Transactions.Core.Indexes;
using CrestApps.OrchardCore.Checkout.Handlers;
using CrestApps.OrchardCore.Core.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using OrchardCore;
using OrchardCore.Modules;
using YesSql;
using YesSql.Services;
using ISession = YesSql.ISession;
using CrestApps.OrchardCore.Checkout.Core.Indexes;

namespace CrestApps.OrchardCore.Checkout.Core.Services;

/// <summary>
/// The default YesSql-backed <see cref="ICheckoutSessionStore"/>. It enforces session ownership so an
/// anonymous checkout session can never be resumed by a different visitor, and runs the checkout handlers
/// when a new session is activated so features contribute their steps and billing items.
/// </summary>
public sealed class CheckoutSessionStore : ICheckoutSessionStore
{
    /// <summary>
    /// The scope of the guest tokens that prove a browser owns a guest's checkout: its cookie, its protection and the
    /// header an API client sends it in. A browser that is handed a checkout gets a token in this scope.
    /// </summary>
    public static readonly GuestSessionTokenScope GuestTokenScope = new(
        CheckoutConstants.GuestTokenCookieName,
        CheckoutConstants.GuestTokenProtectorPurpose,
        TimeSpan.FromDays(30),
        HeaderName: "X-Checkout-Token");

    private readonly IHttpContextAccessor _contextAccessor;
    private readonly IClientIPAddressAccessor _clientIPAddressAccessor;
    private readonly GuestSessionTokenManager _guestTokenManager;
    private readonly IEnumerable<ICheckoutHandler> _checkoutHandlers;
    private readonly ILogger<CheckoutSessionStore> _logger;
    private readonly IClock _clock;
    private readonly ISession _session;

    public CheckoutSessionStore(
        IHttpContextAccessor contextAccessor,
        IClientIPAddressAccessor clientIPAddressAccessor,
        GuestSessionTokenManager guestTokenManager,
        IEnumerable<ICheckoutHandler> checkoutHandlers,
        ILogger<CheckoutSessionStore> logger,
        IClock clock,
        ISession session)
    {
        _contextAccessor = contextAccessor;
        _clientIPAddressAccessor = clientIPAddressAccessor;
        _guestTokenManager = guestTokenManager;
        _checkoutHandlers = checkoutHandlers;
        _logger = logger;
        _clock = clock;
        _session = session;
    }

    /// <inheritdoc/>
    public async Task<CheckoutSession> GetAsync(string sessionId, CancellationToken cancellationToken = default)
    {
        var checkoutSession = await _session.Query<CheckoutSession, CheckoutSessionIndex>(x => x.SessionId == sessionId)
            .FirstOrDefaultAsync(cancellationToken);

        return await InitializeAsync(checkoutSession);
    }

    /// <inheritdoc/>
    public async Task<CheckoutSession> GetAsync(string sessionId, CheckoutSessionStatus status, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(sessionId);

        var query = _session.Query<CheckoutSession, CheckoutSessionIndex>(x => x.SessionId == sessionId && x.Status == status);

        if (_contextAccessor.HttpContext.User.Identity.IsAuthenticated)
        {
            var ownerId = CurrentUserId();

            return await InitializeAsync(await query.Where(x => x.OwnerId == ownerId).FirstOrDefaultAsync(cancellationToken));
        }

        var checkoutSession = await query.Where(x => x.OwnerId == null).FirstOrDefaultAsync(cancellationToken);

        if (checkoutSession is null)
        {
            return null;
        }

        // IMPORTANT: Only the browser that started this checkout was given the ownership token, so this is
        // what keeps one visitor from resuming another's session and reading their contact details and
        // amounts. The IP address and user agent on the session are audit fields and prove nothing.
        if (!_guestTokenManager.Verify(GuestTokenScope, sessionId, checkoutSession.GuestTokenHash))
        {
            return null;
        }

        return await InitializeAsync(checkoutSession);
    }

    // Gives every handler a chance to re-decide what this session looks like for the request that just
    // loaded it. Some of what a step carries cannot be persisted because it is true only for one visitor at
    // one moment: whether an account step applies depends on whether this request is signed in, and a
    // visitor can sign in on another tab midway through. Deciding that once, when the session was created,
    // would show a signed-in customer a registration step they must not fill in.
    private async Task<CheckoutSession> InitializeAsync(CheckoutSession checkoutSession)
    {
        if (checkoutSession is null)
        {
            return null;
        }

        var flow = new CheckoutFlow(checkoutSession);

        await _checkoutHandlers.InvokeAsync((handler, context) => handler.InitializingAsync(context), new CheckoutFlowInitializingContext(flow), _logger);
        await _checkoutHandlers.InvokeAsync((handler, context) => handler.InitializedAsync(context), new CheckoutFlowInitializedContext(flow), _logger);

        // Loading runs after initializing so the guards see the steps as this request will actually render
        // them. This is what stops a customer landing on payment with an earlier step still unfilled, which
        // would take a charge for a checkout that can never be fulfilled.
        await _checkoutHandlers.InvokeAsync((handler, context) => handler.LoadingAsync(context), new CheckoutFlowLoadingContext(flow), _logger);
        await _checkoutHandlers.InvokeAsync((handler, context) => handler.LoadedAsync(context), new CheckoutFlowLoadedContext(flow), _logger);

        return checkoutSession;
    }

    /// <inheritdoc/>
    public Task<CheckoutSession> GetByReferenceAsync(string referenceType, string referenceId, string referenceVersionId = null, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(referenceType);
        ArgumentException.ThrowIfNullOrEmpty(referenceId);

        var query = _session.Query<CheckoutSession, CheckoutSessionIndex>(x => x.ReferenceType == referenceType && x.ReferenceId == referenceId);

        if (!string.IsNullOrEmpty(referenceVersionId))
        {
            query = query.Where(x => x.ReferenceVersionId == referenceVersionId);
        }

        return query.OrderByDescending(x => x.CreatedUtc).FirstOrDefaultAsync(cancellationToken);
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyList<CheckoutSession>> ListByReferenceAsync(string referenceType, string referenceId, int skip, int take, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(referenceType);
        ArgumentException.ThrowIfNullOrEmpty(referenceId);

        var sessions = await _session.Query<CheckoutSession, CheckoutSessionIndex>(x => x.ReferenceType == referenceType && x.ReferenceId == referenceId)
            .OrderBy(x => x.CreatedUtc)
            .ThenBy(x => x.SessionId)
            .Skip(Math.Max(0, skip))
            .Take(Math.Max(1, take))
            .ListAsync(cancellationToken);

        return [.. sessions];
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyList<CheckoutSession>> GetByCustomerAsync(string ownerId, string email, int skip, int take, CancellationToken cancellationToken = default)
    {
        var normalizedEmail = CheckoutSessionCustomerIndexProvider.NormalizeEmail(email);
        var hasOwner = !string.IsNullOrEmpty(ownerId);

        if (!hasOwner && normalizedEmail is null)
        {
            return [];
        }

        // Each branch compares against a value that is present. A null captured into the predicate would match every
        // session that has no owner or no email.
        var query = hasOwner && normalizedEmail is not null
            ? _session.Query<CheckoutSession, CheckoutSessionCustomerIndex>(x => x.OwnerId == ownerId || x.NormalizedEmail == normalizedEmail)
            : hasOwner
                ? _session.Query<CheckoutSession, CheckoutSessionCustomerIndex>(x => x.OwnerId == ownerId)
                : _session.Query<CheckoutSession, CheckoutSessionCustomerIndex>(x => x.NormalizedEmail == normalizedEmail);

        var sessions = await query
            .OrderBy(x => x.CreatedUtc)
            .ThenBy(x => x.SessionId)
            .Skip(Math.Max(0, skip))
            .Take(Math.Max(1, take))
            .ListAsync(cancellationToken);

        return [.. sessions];
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyList<CheckoutSession>> GetManyAsync(IEnumerable<string> sessionIds, CancellationToken cancellationToken = default)
    {
        var ids = sessionIds?
            .Where(id => !string.IsNullOrEmpty(id))
            .Distinct(StringComparer.Ordinal)
            .ToArray() ?? [];

        if (ids.Length == 0)
        {
            return [];
        }

        var sessions = await _session.Query<CheckoutSession, CheckoutSessionIndex>(x => x.SessionId.IsIn(ids))
            .ListAsync(cancellationToken);

        return [.. sessions];
    }

    /// <inheritdoc/>
    public async Task<CheckoutSession> NewAsync(string referenceType, string referenceId, string referenceVersionId = null, Action<CheckoutSession> configure = null, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(referenceType);

        cancellationToken.ThrowIfCancellationRequested();

        var checkoutSession = await GetNewSessionAsync(referenceType, referenceId, referenceVersionId);

        // Before activation, not after: activation is what creates the steps and their charges, so
        // anything that decides what is being bought has to already be on the session.
        configure?.Invoke(checkoutSession);

        var activatingContext = new CheckoutFlowActivatingContext(checkoutSession);

        await _checkoutHandlers.InvokeAsync((handler, context) => handler.ActivatingAsync(context), activatingContext, _logger);

        // A handler that refused what the checkout pays for stops it here, before anything is saved.
        if (activatingContext.Errors.Count > 0)
        {
            throw new CheckoutRejectedException(activatingContext.Errors);
        }

        var flow = new CheckoutFlow(checkoutSession);

        var activatedContext = new CheckoutFlowActivatedContext(flow);

        checkoutSession.CurrentStep = flow.GetFirstStep()?.Key;

        await _checkoutHandlers.InvokeAsync((handler, context) => handler.ActivatedAsync(context), activatedContext, _logger);

        return checkoutSession;
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyList<CheckoutSession>> GetStaleAsync(CheckoutSessionStatus status, DateTime modifiedBeforeUtc, int take, CancellationToken cancellationToken = default)
    {
        var sessions = await _session.Query<CheckoutSession, CheckoutSessionIndex>(x => x.Status == status && x.ModifiedUtc < modifiedBeforeUtc)
            .OrderBy(x => x.ModifiedUtc)
            .Take(Math.Max(1, take))
            .ListAsync(cancellationToken);

        return [.. sessions];
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyList<CheckoutSession>> GetNextStaleAsync(string cursor, CheckoutSessionStatus status, DateTime modifiedBeforeUtc, int take, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(cursor);

        var pageSize = Math.Max(1, take);
        var cursors = await _session.Query<StaleCheckoutCursors>().FirstOrDefaultAsync(cancellationToken);
        var startId = cursors?.AfterIds.GetValueOrDefault(cursor) ?? 0;
        var sessions = await ListAfterAsync(startId);

        if (sessions.Length == 0 && startId > 0)
        {
            // The ones that were left have changed since, so it starts over now rather than with the next call.
            sessions = await ListAfterAsync(0);
        }

        var nextId = sessions.Length > pageSize ? sessions[pageSize - 1].Id : 0;

        if (nextId != startId)
        {
            cursors ??= new StaleCheckoutCursors();
            cursors.AfterIds[cursor] = nextId;

            await _session.SaveAsync(cursors, cancellationToken: cancellationToken);
        }

        // These are read by a background sweep, which has no request to initialize the steps for, so the
        // handlers are not run here. The engine loads each one again, through the initializing path, before
        // it acts on it.
        return [.. sessions.Take(pageSize)];

        // One more than a page tells whether any are left. They are ordered by the id of their document: the sweep saves
        // the ones that still wait, and that gives their index row a new id, so by the row's id they would always be next.
        async Task<CheckoutSession[]> ListAfterAsync(long afterId)
            => [.. await _session.Query<CheckoutSession, CheckoutSessionIndex>(x => x.Status == status && x.ModifiedUtc < modifiedBeforeUtc && x.DocumentId > afterId)
                .OrderBy(x => x.DocumentId)
                .Take(pageSize + 1)
                .ListAsync(cancellationToken)];
    }

    /// <inheritdoc/>
    public Task SaveAsync(CheckoutSession session, CancellationToken cancellationToken = default)
        => _session.SaveAsync(session, cancellationToken: cancellationToken);

    private async Task<CheckoutSession> GetNewSessionAsync(string referenceType, string referenceId, string referenceVersionId)
    {
        var now = _clock.UtcNow;

        var checkoutSession = new CheckoutSession
        {
            SessionId = IdGenerator.GenerateId(),
            ReferenceType = referenceType,
            ReferenceId = referenceId,
            ReferenceVersionId = referenceVersionId,
            CreatedUtc = now,
            ModifiedUtc = now,
            Status = CheckoutSessionStatus.Pending,
        };

        var httpContext = _contextAccessor.HttpContext;

        if (httpContext is null)
        {
            // A session started outside a request (a scheduled charge) has no current user or browser. Its
            // owner is set explicitly by the caller through the configure callback.
            return checkoutSession;
        }

        if (httpContext.User.Identity?.IsAuthenticated == true)
        {
            checkoutSession.OwnerId = CurrentUserId();
        }
        else
        {
            // Recorded for audit only; the token below is what decides who may resume the session.
            // A background task's stand-in request (a scheduled charge) has no remote address or browser.
            checkoutSession.IPAddress = (await _clientIPAddressAccessor.GetIPAddressAsync())?.ToString();
            checkoutSession.AgentInfo = httpContext.Request?.Headers.UserAgent;

            // The token travels in a cookie or header of this response. One that has started, such as a chat connection's
            // or an MCP stream's, can't carry it any more: the checkout then has no token, so it belongs to nobody until
            // the caller gives it to a browser, as an agent's hand-off link does.
            if (!httpContext.Response.HasStarted)
            {
                checkoutSession.GuestTokenHash = _guestTokenManager.Issue(GuestTokenScope, checkoutSession.SessionId);
            }
        }

        return checkoutSession;
    }

    private string CurrentUserId()
        => _contextAccessor.HttpContext.User.FindFirstValue(ClaimTypes.NameIdentifier);
}
