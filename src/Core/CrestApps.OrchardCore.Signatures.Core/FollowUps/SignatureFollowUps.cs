using CrestApps.Core;
using CrestApps.Core.Support;
using CrestApps.OrchardCore.Attachments.Services;
using CrestApps.OrchardCore.Signatures.Core.Services;
using CrestApps.OrchardCore.Signatures.Models;
using CrestApps.OrchardCore.Signatures.Services;
using CrestApps.OrchardCore.WorkQueues;
using CrestApps.OrchardCore.YesSql.Core.WorkQueues;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using OrchardCore.Environment.Shell.Scope;
using OrchardCore.Modules;
using YesSql;
using YesSql.Services;

namespace CrestApps.OrchardCore.Signatures.Core.FollowUps;

/// <summary>
/// Does what follows a change of a signature request: makes the certificate of a signed document and tells each
/// <see cref="ISignatureObserver"/>. Each piece of work is saved in a leased queue together with the change, tried right
/// after the change is saved, in a scope of its own, and tried again by the background task while it fails. So a failure
/// never undoes an answer, never holds up the other work, and is never forgotten.
/// </summary>
public sealed class SignatureFollowUps
{
    /// <summary>
    /// How often a piece of work is tried before it is given up: about a week with the back-off.
    /// </summary>
    public const int MaxAttempts = 35;

    private const int BatchSize = 20;
    private const int MaxBatches = 10;
    private const int MaxErrorLength = 1_000;
    private const int MaxIdsKept = 200;

    private static readonly TimeSpan _lease = TimeSpan.FromMinutes(10);
    private static readonly TimeSpan _missingObserverDelay = TimeSpan.FromHours(1);
    private static readonly TimeSpan _missingObserverLimit = TimeSpan.FromDays(30);
    private static readonly Func<int, TimeSpan> _backoff = LeasedWorkBackoff.Exponential(TimeSpan.FromMinutes(1), TimeSpan.FromHours(6));

    private readonly ILeasedWorkQueue<SignatureWork> _queue;
    private readonly IServiceProvider _services;
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ISession _session;
    private readonly IClock _clock;
    private readonly ILogger _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="SignatureFollowUps"/> class.
    /// </summary>
    /// <param name="queue">The queue.</param>
    /// <param name="services">The services, for the observers.</param>
    /// <param name="scopeFactory">The scope factory used outside a shell scope.</param>
    /// <param name="session">The session.</param>
    /// <param name="clock">The clock.</param>
    /// <param name="logger">The logger.</param>
    public SignatureFollowUps(
        ILeasedWorkQueue<SignatureWork> queue,
        IServiceProvider services,
        IServiceScopeFactory scopeFactory,
        ISession session,
        IClock clock,
        ILogger<SignatureFollowUps> logger)
    {
        _queue = queue;
        _services = services;
        _scopeFactory = scopeFactory;
        _session = session;
        _clock = clock;
        _logger = logger;
    }

    /// <summary>
    /// Adds the work that follows a change to the caller's unit of work, and notes it on the request. The caller saves
    /// the request and the work together, then runs the work with <see cref="RunAsync"/>.
    /// </summary>
    /// <param name="request">The request.</param>
    /// <param name="change">What happened to it.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>The work, in the order it is done.</returns>
    public async Task<IReadOnlyList<SignatureFollowUp>> AddAsync(SignatureRequest request, SignatureRequestEvent change, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var added = new List<SignatureFollowUp>();

        // The certificate first, so an observer that is told of the signature can say where the signed copy is.
        if (change == SignatureRequestEvent.Signed)
        {
            added.Add(new SignatureFollowUp(await EnqueueAsync(request, change, observer: null, cancellationToken), RunsAfterResponse: false));
        }

        foreach (var observer in _services.GetServices<ISignatureObserver>())
        {
            added.Add(new SignatureFollowUp(await EnqueueAsync(request, change, observer.GetType().FullName, cancellationToken), observer.RunsAfterResponse));
        }

        var metadata = request.GetOrCreate<SignatureWorkMetadata>();
        metadata.Ids = [.. metadata.Ids.Concat(added.Select(work => work.WorkId)).TakeLast(MaxIdsKept)];
        request.Put(metadata);

        return added;
    }

    /// <summary>
    /// Does the work added for a change, once the change is saved. It never throws for work that fails: that work stays
    /// in the queue.
    /// </summary>
    /// <param name="added">The work.</param>
    /// <returns>A task.</returns>
    public async Task RunAsync(IReadOnlyList<SignatureFollowUp> added)
    {
        ArgumentNullException.ThrowIfNull(added);

        var later = added.Where(work => work.RunsAfterResponse).Select(work => work.WorkId).ToArray();

        foreach (var work in added.Where(work => !work.RunsAfterResponse))
        {
            await RunAsync(work.WorkId);
        }

        if (later.Length == 0)
        {
            return;
        }

        if (ShellScope.Current is not null)
        {
            ShellScope.AddDeferredTask(async scope =>
            {
                var followUps = scope.ServiceProvider.GetRequiredService<SignatureFollowUps>();

                foreach (var workId in later)
                {
                    await followUps.RunAsync(workId);
                }
            });

            return;
        }

        foreach (var workId in later)
        {
            await RunAsync(workId);
        }
    }

    /// <summary>
    /// Does the work that is due, oldest first, a batch at a time.
    /// </summary>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>How many pieces of work were done, and how many failed.</returns>
    public async Task<(int Done, int Failed)> RunDueAsync(CancellationToken cancellationToken = default)
    {
        var done = 0;
        var failed = 0;

        for (var batch = 0; batch < MaxBatches && !cancellationToken.IsCancellationRequested; batch++)
        {
            var claimed = await _queue.ClaimDueAsync(BatchSize, _lease, cancellationToken);

            foreach (var work in claimed)
            {
                if (await SettleAsync(work))
                {
                    done++;
                }
                else
                {
                    failed++;
                }
            }

            if (claimed.Count < BatchSize)
            {
                break;
            }
        }

        return (done, failed);
    }

    /// <summary>
    /// Lists the work of a request that is not done yet, given up work included.
    /// </summary>
    /// <param name="request">The request.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>The work, oldest first.</returns>
    public async Task<IReadOnlyList<SignatureWork>> ListOutstandingAsync(SignatureRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var ids = request.GetOrCreate<SignatureWorkMetadata>().Ids.ToArray();

        if (ids.Length == 0)
        {
            return [];
        }

        var work = await _session.Query<SignatureWork, LeasedWorkItemIndex>(index => index.ItemId.IsIn(ids), collection: SignatureWork.CollectionName)
            .ListAsync(cancellationToken);

        return [.. work.OrderBy(item => Array.IndexOf(ids, item.ItemId))];
    }

    /// <summary>
    /// Tries the work of a request that is not done yet again now, given up work included.
    /// </summary>
    /// <param name="request">The request.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>How many pieces of work are still not done.</returns>
    public async Task<int> RetryAsync(SignatureRequest request, CancellationToken cancellationToken = default)
    {
        var outstanding = await ListOutstandingAsync(request, cancellationToken);
        var retried = outstanding.Where(work => work.Status != LeasedWorkItemStatus.Claimed).ToArray();

        foreach (var work in retried)
        {
            work.Status = LeasedWorkItemStatus.Pending;
            work.AttemptCount = 0;
            work.NextAttemptUtc = _clock.UtcNow;

            await _session.SaveAsync(work, checkConcurrency: true, collection: SignatureWork.CollectionName, cancellationToken: cancellationToken);
        }

        await _session.SaveChangesAsync(cancellationToken);

        foreach (var work in retried)
        {
            _session.Detach(work, SignatureWork.CollectionName);
            await RunAsync(work.ItemId);
        }

        return (await ListOutstandingAsync(request, cancellationToken)).Count;
    }

    private async Task<string> EnqueueAsync(SignatureRequest request, SignatureRequestEvent change, string observer, CancellationToken cancellationToken)
    {
        var work = new SignatureWork
        {
            RequestId = request.ItemId,
            Event = change,
            Observer = observer,
            LinkNonce = request.LinkNonce,
            CreatedUtc = _clock.UtcNow,
        };

        await _queue.EnqueueAsync(work, cancellationToken);

        return work.ItemId;
    }

    private async Task RunAsync(string workId)
    {
        try
        {
            var work = await _queue.TryClaimAsync(workId, _lease, CancellationToken.None);

            if (work is not null)
            {
                await SettleAsync(work);
            }
        }
        catch (Exception ex) when (!ex.IsFatal())
        {
            // The work is still in the queue, so the background task does it.
            _logger.LogError(ex, "The follow-up work '{WorkId}' of a signature request could not be run; it is tried again later.", workId.SanitizeLogValue());
        }
    }

    // Returns whether nothing is left to do.
    private async Task<bool> SettleAsync(SignatureWork work)
    {
        WorkOutcome outcome = null;

        try
        {
            // A scope of its own: what one observer writes, or fails to write, never reaches another or the answer.
            await InScopeAsync(async services =>
            {
                outcome = await DoAsync(services, work);

                // Saved here rather than when the scope ends, so work whose writes fail counts as failed.
                await services.GetRequiredService<ISession>().SaveChangesAsync(CancellationToken.None);
            });
        }
        catch (Exception ex) when (!ex.IsFatal())
        {
            _logger.LogError(ex, "{Work} failed for the signature request '{RequestId}'; it is tried again later.", Describe(work), work.RequestId.SanitizeLogValue());
            outcome = WorkOutcome.Retry(ex.Message);
        }

        switch (outcome)
        {
            case { Kind: WorkOutcomeKind.Wait }:
                await _queue.RetryAsync(work, Fit(outcome.Error), _ => _missingObserverDelay, countAttempt: false, cancellationToken: CancellationToken.None);

                return false;

            case { Kind: WorkOutcomeKind.GiveUp }:
                _logger.LogError("{Work} was given up for the signature request '{RequestId}': {Error}", Describe(work), work.RequestId.SanitizeLogValue(), outcome.Error.SanitizeLogValue());
                await _queue.AbandonAsync(work, Fit(outcome.Error), cancellationToken: CancellationToken.None);

                return false;

            case { Kind: WorkOutcomeKind.Retry }:
                if (await _queue.RetryAsync(work, Fit(outcome.Error), _backoff, cancellationToken: CancellationToken.None) == LeasedWorkItemStatus.DeadLettered)
                {
                    _logger.LogError("{Work} was given up for the signature request '{RequestId}' after {Attempts} attempts. Run it again from the request's page.", Describe(work), work.RequestId.SanitizeLogValue(), MaxAttempts);
                }

                return false;

            default:
                await _queue.CompleteAsync(work, cancellationToken: CancellationToken.None);

                return true;
        }
    }

    private async Task<WorkOutcome> DoAsync(IServiceProvider services, SignatureWork work)
    {
        var request = await services.GetRequiredService<SignatureRequestStore>().FindByIdAsync(work.RequestId, CancellationToken.None);

        if (request is null)
        {
            // The request is gone, so nothing is left to do for it.
            return null;
        }

        if (work.IsCertificate)
        {
            return await StoreCertificateAsync(services, request);
        }

        var observer = services.GetServices<ISignatureObserver>().FirstOrDefault(observer => string.Equals(observer.GetType().FullName, work.Observer, StringComparison.Ordinal));

        if (observer is null)
        {
            // Its feature is off. It is told once the feature is back, unless that takes too long.
            return work.CreatedUtc + _missingObserverLimit < _clock.UtcNow
                ? WorkOutcome.GiveUp("The observer is no longer registered.")
                : WorkOutcome.Wait("The feature of the observer is off.");
        }

        switch (work.Event)
        {
            case SignatureRequestEvent.Requested:
                await observer.RequestedAsync(request, await GetSignUrlAsync(services, request, work), CancellationToken.None);
                break;

            case SignatureRequestEvent.Signed:
                await observer.SignedAsync(request, CancellationToken.None);
                break;

            case SignatureRequestEvent.Declined:
                await observer.DeclinedAsync(request, CancellationToken.None);
                break;

            default:
                await observer.RevokedAsync(request, CancellationToken.None);
                break;
        }

        return null;
    }

    private static async Task<WorkOutcome> StoreCertificateAsync(IServiceProvider services, SignatureRequest request)
    {
        if (request.Evidence is null || !string.IsNullOrEmpty(request.CertificateAttachmentId))
        {
            return null;
        }

        var certificates = services.GetRequiredService<ISignatureCertificateService>();

        if (!(await certificates.VerifyAsync(request, CancellationToken.None)).IsDocumentIntact)
        {
            return WorkOutcome.GiveUp("The text kept is no longer the text that was signed.");
        }

        var attachmentId = await certificates.StoreAsync(request, CancellationToken.None);

        if (string.IsNullOrEmpty(attachmentId))
        {
            return WorkOutcome.Retry("The certificate could not be kept.");
        }

        try
        {
            await services.GetRequiredService<SignatureRequestStore>().UpdateAsync(request, CancellationToken.None);
            await services.GetRequiredService<ISession>().SaveChangesAsync(CancellationToken.None);
        }
        catch
        {
            if (services.GetService<IAttachmentService>() is { } attachments)
            {
                await attachments.DiscardUncommittedAsync(attachmentId, CancellationToken.None);
            }

            throw;
        }

        return null;
    }

    // The link itself is never kept: it is made again from the request, and only while it is still the request's link.
    private async Task<string> GetSignUrlAsync(IServiceProvider services, SignatureRequest request, SignatureWork work)
    {
        if (request.GetStatus(_clock.UtcNow) != SignatureRequestStatus.Pending || !string.Equals(request.LinkNonce, work.LinkNonce, StringComparison.Ordinal))
        {
            return null;
        }

        var links = services.GetRequiredService<SignatureLinks>();

        return await links.GetUrlAsync(links.CreateToken(request));
    }

    private async Task InScopeAsync(Func<IServiceProvider, Task> operation)
    {
        if (ShellScope.Current is not null)
        {
            await ShellScope.UsingChildScopeAsync(scope => operation(scope.ServiceProvider));

            return;
        }

        await using var scope = _scopeFactory.CreateAsyncScope();

        await operation(scope.ServiceProvider);
    }

    private static string Describe(SignatureWork work)
        => work.IsCertificate ? "Making the certificate" : $"Telling the observer {work.Observer} ({work.Event})";

    private static string Fit(string error)
        => error?.Length > MaxErrorLength ? error[..MaxErrorLength] : error;

    private enum WorkOutcomeKind
    {
        Retry,
        Wait,
        GiveUp,
    }

    private sealed record WorkOutcome(WorkOutcomeKind Kind, string Error)
    {
        public static WorkOutcome Retry(string error) => new(WorkOutcomeKind.Retry, error);

        public static WorkOutcome Wait(string error) => new(WorkOutcomeKind.Wait, error);

        public static WorkOutcome GiveUp(string error) => new(WorkOutcomeKind.GiveUp, error);
    }
}

/// <summary>
/// A piece of work added for a change of a signature request.
/// </summary>
/// <param name="WorkId">The id of the work in the queue.</param>
/// <param name="RunsAfterResponse">Whether it waits until the response is sent.</param>
public readonly record struct SignatureFollowUp(string WorkId, bool RunsAfterResponse);
