using System.Globalization;
using System.Text.Json;
using CrestApps.Core;
using CrestApps.OrchardCore.Core.Services;
using CrestApps.OrchardCore.Payments.Models;
using CrestApps.OrchardCore.Subscriptions.Models;
using CrestApps.OrchardCore.Subscriptions.Services;
using CrestApps.OrchardCore.WorkQueues;
using Microsoft.Extensions.Logging;
using OrchardCore.ContentManagement;
using OrchardCore.Locking.Distributed;
using OrchardCore.Modules;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.Subscriptions.Core.Services;

/// <summary>
/// The default <see cref="ISubscriptionPlanChangeService"/>.
/// </summary>
/// <remarks>
/// The order is what keeps money and agreement together: the change is saved first, then the payment provider is asked with
/// the change's own idempotency key, then the agreement is put on the new plan. Whatever stops in between is taken up again
/// by the queue, or by the provider's own notice, and ends the same way.
/// </remarks>
public sealed class SubscriptionPlanChangeService : ISubscriptionPlanChangeService
{
    private const string QuotePurpose = "CrestApps.OrchardCore.Subscriptions.PlanChange";

    private static readonly TimeSpan _quoteLifetime = TimeSpan.FromMinutes(30);
    private static readonly TimeSpan _retryAfter = TimeSpan.FromMinutes(2);

    private readonly ISubscriptionManager _subscriptions;
    private readonly SubscriptionPlanCatalog _catalog;
    private readonly SubscriptionPlanReader _plans;
    private readonly SubscriptionPlanBilling _billing;
    private readonly IEnumerable<ISubscriptionPlanChangeRule> _rules;
    private readonly IEnumerable<ISubscriptionLifecycleHandler> _handlers;
    private readonly ILeasedWorkQueue<SubscriptionPlanChangeWork> _queue;
    private readonly SignedTokenService _tokens;
    private readonly IDistributedLock _locks;
    private readonly ISession _session;
    private readonly IClock _clock;
    private readonly ILogger _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="SubscriptionPlanChangeService"/> class.
    /// </summary>
    /// <param name="subscriptions">The agreements.</param>
    /// <param name="catalog">The plans an agreement can be changed to.</param>
    /// <param name="plans">Reads what a plan grants.</param>
    /// <param name="billing">Changes what is billed.</param>
    /// <param name="rules">What a change means for what a plan delivers.</param>
    /// <param name="handlers">The handlers told that an agreement changed.</param>
    /// <param name="queue">The changes that have to go on later.</param>
    /// <param name="tokens">Signs what was shown to the subscriber.</param>
    /// <param name="locks">The lock of an agreement.</param>
    /// <param name="session">The session the agreement is saved with.</param>
    /// <param name="clock">The clock.</param>
    /// <param name="logger">The logger.</param>
    public SubscriptionPlanChangeService(
        ISubscriptionManager subscriptions,
        SubscriptionPlanCatalog catalog,
        SubscriptionPlanReader plans,
        SubscriptionPlanBilling billing,
        IEnumerable<ISubscriptionPlanChangeRule> rules,
        IEnumerable<ISubscriptionLifecycleHandler> handlers,
        ILeasedWorkQueue<SubscriptionPlanChangeWork> queue,
        SignedTokenService tokens,
        IDistributedLock locks,
        ISession session,
        IClock clock,
        ILogger<SubscriptionPlanChangeService> logger)
    {
        _subscriptions = subscriptions;
        _catalog = catalog;
        _plans = plans;
        _billing = billing;
        _rules = rules;
        _handlers = handlers;
        _queue = queue;
        _tokens = tokens;
        _locks = locks;
        _session = session;
        _clock = clock;
        _logger = logger;
    }

    /// <inheritdoc/>
    public async Task<SubscriptionPlanOffers> GetOffersAsync(Subscription subscription, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(subscription);

        var current = await _plans.FindAsync(subscription.ReferenceId, subscription.ReferenceVersionId);

        return await CheckAsync(subscription, current, cancellationToken) is var problem and not SubscriptionPlanChangeProblem.None
            ? new SubscriptionPlanOffers(problem, [])
            : new SubscriptionPlanOffers(SubscriptionPlanChangeProblem.None, await ListAsync(subscription, current));
    }

    /// <inheritdoc/>
    public async Task<SubscriptionPlanChangeQuote> PreviewAsync(Subscription subscription, string planId, string priceId, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(subscription);

        var (problem, current, offer) = await FindOfferAsync(subscription, planId, priceId, cancellationToken);

        if (problem != SubscriptionPlanChangeProblem.None)
        {
            return new SubscriptionPlanChangeQuote { Problem = problem, Offer = offer };
        }

        // A payment provider counts in whole seconds.
        var now = _clock.UtcNow;
        var change = CreateChange(subscription, offer, new DateTime(now.Ticks - (now.Ticks % TimeSpan.TicksPerSecond), DateTimeKind.Utc));
        var inTrial = SubscriptionTransitionRules.IsInTrial(subscription, now);
        var quote = new SubscriptionPlanChangeQuote
        {
            Offer = offer,
            InTrial = inTrial,
            AtPeriodEnd = change.AtPeriodEnd,
            EffectiveUtc = change.EffectiveUtc,
            NextBillingUtc = inTrial || change.AtPeriodEnd || SubscriptionPlanChanges.HasSameInterval(subscription, offer)
                ? subscription.CurrentPeriodEndUtc
                : change.DurationType.AddTo(change.ProrationUtc, change.BillingDuration),
            Charge = change.DueNow + change.Credit,
            Credit = change.Credit,
            DueNow = change.DueNow,
            IsInvoiced = _billing.IsInvoicedHere(subscription),
        };

        if (!inTrial && !change.AtPeriodEnd && await _billing.PreviewAsync(subscription, change, cancellationToken) is { } asked)
        {
            if (!asked.Succeeded)
            {
                return new SubscriptionPlanChangeQuote { Problem = SubscriptionPlanChangeProblem.ProviderUnavailable, Offer = offer };
            }

            (quote.Charge, quote.Credit, quote.DueNow) = (asked.Charge, asked.Credit, asked.DueNow);
        }

        var notes = new List<SubscriptionPlanChangeNote>();

        foreach (var rule in _rules)
        {
            notes.AddRange(await rule.DescribeAsync(subscription, current, offer.Plan, cancellationToken));
        }

        quote.Notes = notes;
        quote.Token = _tokens.Protect(QuotePurpose, JsonSerializer.Serialize(new PlanChangeTicket
        {
            SubscriptionId = subscription.ItemId,
            Basis = GetBasis(subscription),
            PlanId = planId,
            PlanVersionId = offer.Plan.ContentItemVersionId,
            PriceId = offer.PriceId,
            Amount = offer.Amount,
            ProrationUtc = change.ProrationUtc,
            Credit = quote.Credit,
            DueNow = quote.DueNow,
        }), _quoteLifetime);

        return quote;
    }

    /// <inheritdoc/>
    public async Task<SubscriptionPlanChangeResult> ChangeAsync(string subscriptionId, string token, string requestedBy, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(subscriptionId);

        var ticket = ReadTicket(token);

        if (!string.Equals(ticket?.SubscriptionId, subscriptionId, StringComparison.Ordinal))
        {
            return new SubscriptionPlanChangeResult(SubscriptionPlanChangeProblem.QuoteOutdated, await _subscriptions.FindByIdAsync(subscriptionId, cancellationToken));
        }

        return await WithLockAsync(subscriptionId, async subscription =>
        {
            // The second click of two, or a page sent again.
            if (subscription.PlanChange is { } pending && IsSame(pending, ticket))
            {
                return new SubscriptionPlanChangeResult(
                    pending.State == SubscriptionPlanChangeState.Scheduled ? SubscriptionPlanChangeProblem.None : SubscriptionPlanChangeProblem.InProgress,
                    subscription);
            }

            var (problem, _, offer) = await FindOfferAsync(subscription, ticket.PlanId, ticket.PriceId, cancellationToken);

            // The second click found the plan changed by the first.
            if (problem == SubscriptionPlanChangeProblem.SamePlan && subscription.PlanChangedUtc is not null)
            {
                return new SubscriptionPlanChangeResult(SubscriptionPlanChangeProblem.None, subscription);
            }

            if (problem != SubscriptionPlanChangeProblem.None)
            {
                return new SubscriptionPlanChangeResult(problem, subscription);
            }

            if (!string.Equals(ticket.Basis, GetBasis(subscription), StringComparison.Ordinal) ||
                !string.Equals(ticket.PlanVersionId, offer.Plan.ContentItemVersionId, StringComparison.Ordinal) ||
                ticket.Amount != offer.Amount)
            {
                return new SubscriptionPlanChangeResult(SubscriptionPlanChangeProblem.QuoteOutdated, subscription);
            }

            var change = CreateChange(subscription, offer, ticket.ProrationUtc);

            change.Id = UniqueId.GenerateId();
            change.Credit = ticket.Credit;
            change.DueNow = ticket.DueNow;
            change.RequestedUtc = _clock.UtcNow;
            change.RequestedBy = requestedBy;

            foreach (var entitlement in await _plans.ReadEntitlementsAsync(offer.Plan, cancellationToken))
            {
                change.Entitlements.Add(entitlement);
            }

            foreach (var kind in _plans.GetKinds())
            {
                change.ReplacedKinds.Add(kind);
            }

            subscription.PlanChange = change;

            return await RequestAsync(subscription, cancellationToken);
        }, cancellationToken);
    }

    /// <inheritdoc/>
    public Task<SubscriptionPlanChangeResult> KeepCurrentPlanAsync(string subscriptionId, string requestedBy, CancellationToken cancellationToken = default)
        => WithLockAsync(subscriptionId, async subscription =>
        {
            if (subscription.PlanChange is not { } change)
            {
                return new SubscriptionPlanChangeResult(SubscriptionPlanChangeProblem.None, subscription);
            }

            if (change.State != SubscriptionPlanChangeState.Scheduled)
            {
                return new SubscriptionPlanChangeResult(SubscriptionPlanChangeProblem.InProgress, subscription);
            }

            // Too late: the new plan is being billed already.
            if (SubscriptionPlanChanges.IsDue(subscription, _clock.UtcNow))
            {
                return await CompleteAsync(subscription, periodEndUtc: null, cancellationToken);
            }

            change.State = SubscriptionPlanChangeState.Withdrawing;
            change.RequestedBy = requestedBy;

            return await RequestAsync(subscription, cancellationToken);
        }, cancellationToken);

    /// <inheritdoc/>
    public Task<SubscriptionPlanChangeResult> ContinueAsync(string subscriptionId, string confirmedByProvider = null, CancellationToken cancellationToken = default)
        => WithLockAsync(subscriptionId, async subscription =>
        {
            if (subscription.PlanChange is not { } change)
            {
                return new SubscriptionPlanChangeResult(SubscriptionPlanChangeProblem.None, subscription);
            }

            if (change.State == SubscriptionPlanChangeState.Scheduled)
            {
                return SubscriptionPlanChanges.IsDue(subscription, _clock.UtcNow)
                    ? await CompleteAsync(subscription, periodEndUtc: null, cancellationToken)
                    : new SubscriptionPlanChangeResult(SubscriptionPlanChangeProblem.None, subscription);
            }

            if (confirmedByProvider is not null)
            {
                return string.Equals(confirmedByProvider, SubscriptionPlanBilling.GetMark(change, change.State == SubscriptionPlanChangeState.Withdrawing), StringComparison.Ordinal)
                    ? await AcceptAsync(subscription, periodEndUtc: null, cancellationToken)
                    : new SubscriptionPlanChangeResult(SubscriptionPlanChangeProblem.InProgress, subscription);
            }

            return await AskAsync(subscription, cancellationToken);
        }, cancellationToken);

    // Saves what is about to be asked before it is, with the work that asks again. An agreement this site invoices itself has
    // nobody to ask, so all of it is one unit of work.
    private async Task<SubscriptionPlanChangeResult> RequestAsync(Subscription subscription, CancellationToken cancellationToken)
    {
        if (_billing.IsInvoicedHere(subscription))
        {
            return await AskAsync(subscription, cancellationToken);
        }

        await _subscriptions.UpdateAsync(subscription, cancellationToken: cancellationToken);
        await EnqueueAsync(subscription.ItemId, _clock.UtcNow + _retryAfter, cancellationToken);
        await _session.SaveChangesAsync(cancellationToken);

        // The session lets go of what it saved.
        return await AskAsync(await _subscriptions.FindByIdAsync(subscription.ItemId, cancellationToken), cancellationToken);
    }

    private async Task<SubscriptionPlanChangeResult> AskAsync(Subscription subscription, CancellationToken cancellationToken)
    {
        var change = subscription.PlanChange;
        var isWithdrawn = change.State == SubscriptionPlanChangeState.Withdrawing;
        var answer = isWithdrawn
            ? await _billing.WithdrawAsync(subscription, change, cancellationToken)
            : await _billing.ApplyAsync(subscription, change, cancellationToken);

        if (answer.Succeeded)
        {
            return await AcceptAsync(subscription, answer.CurrentPeriodEndUtc, cancellationToken);
        }

        if (answer.IsUncertain)
        {
            return new SubscriptionPlanChangeResult(SubscriptionPlanChangeProblem.InProgress, subscription, answer.ErrorMessage);
        }

        // Refused for certain: everything stays as it was.
        if (isWithdrawn)
        {
            change.State = SubscriptionPlanChangeState.Scheduled;
        }
        else
        {
            subscription.PlanChange = null;
        }

        AddEvent(subscription, isWithdrawn
            ? $"The change to '{change.Title}' could not be taken back: {answer.ErrorMessage}"
            : $"The plan was not changed to '{change.Title}': {answer.ErrorMessage}", change.RequestedBy, SubscriptionEventType.Note);

        await SaveAsync(subscription, cancellationToken);

        return new SubscriptionPlanChangeResult(
            answer.IsPaymentRefused ? SubscriptionPlanChangeProblem.PaymentRefused : SubscriptionPlanChangeProblem.ProviderRefused,
            subscription,
            answer.ErrorMessage);
    }

    // Records what the payment provider agreed to.
    private async Task<SubscriptionPlanChangeResult> AcceptAsync(Subscription subscription, DateTime? periodEndUtc, CancellationToken cancellationToken)
    {
        var change = subscription.PlanChange;

        if (change.State == SubscriptionPlanChangeState.Withdrawing)
        {
            subscription.PlanChange = null;
            AddEvent(subscription, $"The change to '{change.Title}' was taken back.", change.RequestedBy, SubscriptionEventType.Changed);

            return await SaveAsync(subscription, cancellationToken);
        }

        if (!change.AtPeriodEnd)
        {
            return await CompleteAsync(subscription, periodEndUtc, cancellationToken);
        }

        change.State = SubscriptionPlanChangeState.Scheduled;
        AddEvent(subscription, $"The plan changes to '{change.Title}' at the end of the paid period.", change.RequestedBy, SubscriptionEventType.Note);
        await EnqueueAsync(subscription.ItemId, change.EffectiveUtc, cancellationToken);

        return await SaveAsync(subscription, cancellationToken);
    }

    private async Task<SubscriptionPlanChangeResult> CompleteAsync(Subscription subscription, DateTime? periodEndUtc, CancellationToken cancellationToken)
    {
        var changed = SubscriptionPlanChanges.Complete(subscription, _clock.UtcNow, periodEndUtc);

        await _subscriptions.UpdateAsync(subscription, cancellationToken: cancellationToken);
        await _handlers.InvokeAsync(
            (handler, context) => handler.ChangedAsync(context),
            new SubscriptionLifecycleContext(subscription, subscription.Status, changed.Change.RequestedBy) { PlanChanged = changed },
            _logger);

        return await SaveAsync(subscription, cancellationToken);
    }

    // Saved before the lock is let go: whoever takes it next has to read what was changed.
    private async Task<SubscriptionPlanChangeResult> SaveAsync(Subscription subscription, CancellationToken cancellationToken)
    {
        await _subscriptions.UpdateAsync(subscription, cancellationToken: cancellationToken);
        await _session.SaveChangesAsync(cancellationToken);

        return new SubscriptionPlanChangeResult(SubscriptionPlanChangeProblem.None, subscription);
    }

    private async Task<SubscriptionPlanChangeResult> WithLockAsync(string subscriptionId, Func<Subscription, Task<SubscriptionPlanChangeResult>> change, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrEmpty(subscriptionId);

        var (locker, locked) = await _locks.TryAcquireLockAsync(SubscriptionLocks.GetKey(subscriptionId), SubscriptionLocks.Timeout, SubscriptionLocks.Expiration);

        if (!locked)
        {
            return new SubscriptionPlanChangeResult(SubscriptionPlanChangeProblem.Busy, await _subscriptions.FindByIdAsync(subscriptionId, cancellationToken));
        }

        await using var _ = locker;

        // What the caller read before the lock may be stale, and the session would hand it out again.
        if (await _subscriptions.FindByIdAsync(subscriptionId, cancellationToken) is { } seen)
        {
            _session.Detach(seen, SubscriptionConstants.SubscriptionCollectionName);
        }

        return await _subscriptions.FindByIdAsync(subscriptionId, cancellationToken) is { } subscription
            ? await change(subscription)
            : new SubscriptionPlanChangeResult(SubscriptionPlanChangeProblem.NotFound, null);
    }

    private async Task<(SubscriptionPlanChangeProblem Problem, ContentItem Current, SubscriptionPlanOffer Offer)> FindOfferAsync(
        Subscription subscription,
        string planId,
        string priceId,
        CancellationToken cancellationToken)
    {
        var current = await _plans.FindAsync(subscription.ReferenceId, subscription.ReferenceVersionId);
        var problem = await CheckAsync(subscription, current, cancellationToken);

        if (problem != SubscriptionPlanChangeProblem.None)
        {
            return (problem, current, null);
        }

        var offer = (await ListAsync(subscription, current)).FirstOrDefault(offer =>
            string.Equals(offer.Plan.ContentItemId, planId, StringComparison.Ordinal) &&
            string.Equals(offer.PriceId ?? string.Empty, priceId ?? string.Empty, StringComparison.Ordinal));

        return offer switch
        {
            null => (SubscriptionPlanChangeProblem.NotOffered, current, null),
            { IsCurrent: true } => (SubscriptionPlanChangeProblem.SamePlan, current, offer),
            _ => (SubscriptionPlanChangeProblem.None, current, offer),
        };
    }

    private async Task<SubscriptionPlanChangeProblem> CheckAsync(Subscription subscription, ContentItem current, CancellationToken cancellationToken)
    {
        if (subscription.PlanChange is { } change)
        {
            return change.State == SubscriptionPlanChangeState.Scheduled ? SubscriptionPlanChangeProblem.ChangeWaiting : SubscriptionPlanChangeProblem.InProgress;
        }

        var problem = subscription switch
        {
            { Status: not (SubscriptionStatus.Active or SubscriptionStatus.Trialing) } => SubscriptionPlanChangeProblem.NotRunning,
            { CancelAtPeriodEnd: true } => SubscriptionPlanChangeProblem.Ending,
            { BillingCycleLimit: > 0 } => SubscriptionPlanChangeProblem.FixedTerm,
            { Lines.Count: > 1 } => SubscriptionPlanChangeProblem.SeveralItems,
            _ when !SubscriptionCheckout.IsSubscriptionReference(subscription.ReferenceType) || !_billing.CanChange(subscription) => SubscriptionPlanChangeProblem.NotSupported,
            _ => SubscriptionPlanChangeProblem.None,
        };

        foreach (var rule in _rules)
        {
            if (problem != SubscriptionPlanChangeProblem.None)
            {
                break;
            }

            problem = await rule.CheckAsync(subscription, current, cancellationToken);
        }

        return problem;
    }

    private async Task<IReadOnlyList<SubscriptionPlanOffer>> ListAsync(Subscription subscription, ContentItem current)
    {
        var offers = new List<SubscriptionPlanOffer>();

        foreach (var plan in await _catalog.FindPlansAsync(current))
        {
            if (_rules.All(rule => rule.Allows(current, plan)))
            {
                offers.AddRange(await _catalog.GetOffersAsync(subscription, plan));
            }
        }

        return offers;
    }

    // A change that would leave the subscriber with money owed to them waits for the end of what they paid for.
    private static SubscriptionPlanChange CreateChange(Subscription subscription, SubscriptionPlanOffer offer, DateTime prorationUtc)
    {
        var change = new SubscriptionPlanChange
        {
            PlanId = offer.Plan.ContentItemId,
            PlanVersionId = offer.Plan.ContentItemVersionId,
            PriceId = offer.PriceId,
            Quantity = offer.Quantity,
            Title = offer.Title,
            Amount = offer.Amount,
            BillingDuration = offer.BillingDuration,
            DurationType = offer.DurationType,
            ProrationUtc = prorationUtc,
            EffectiveUtc = prorationUtc,
        };

        if (SubscriptionTransitionRules.IsInTrial(subscription, prorationUtc))
        {
            return change;
        }

        var (charge, credit) = SubscriptionPlanChanges.Prorate(subscription, offer, prorationUtc);

        if (charge < credit)
        {
            change.AtPeriodEnd = true;
            change.EffectiveUtc = subscription.CurrentPeriodEndUtc;
        }
        else
        {
            change.Credit = credit;
            change.DueNow = charge - credit;
        }

        return change;
    }

    private async Task EnqueueAsync(string subscriptionId, DateTime dueUtc, CancellationToken cancellationToken)
        => await _queue.EnqueueAsync(
            new SubscriptionPlanChangeWork
            {
                ItemId = UniqueId.GenerateId(),
                SubscriptionId = subscriptionId,
                NextAttemptUtc = dueUtc,
            },
            cancellationToken);

    private void AddEvent(Subscription subscription, string message, string source, SubscriptionEventType type)
        => subscription.Events.Add(new SubscriptionEvent { CreatedUtc = _clock.UtcNow, Type = type, Source = source, Message = message });

    // What the amounts of a quote were worked out from.
    private static string GetBasis(Subscription subscription)
        => string.Create(CultureInfo.InvariantCulture, $"{subscription.ReferenceId}|{subscription.PriceId}|{subscription.Amount:0.########}|{subscription.CurrentPeriodEndUtc.Ticks}|{subscription.Status}");

    private static bool IsSame(SubscriptionPlanChange change, PlanChangeTicket ticket)
        => string.Equals(change.PlanId, ticket.PlanId, StringComparison.Ordinal) &&
            string.Equals(change.PriceId ?? string.Empty, ticket.PriceId ?? string.Empty, StringComparison.Ordinal) &&
            change.ProrationUtc == ticket.ProrationUtc;

    private PlanChangeTicket ReadTicket(string token)
    {
        var value = _tokens.Unprotect(QuotePurpose, token);

        return string.IsNullOrEmpty(value) ? null : JsonSerializer.Deserialize<PlanChangeTicket>(value);
    }

    private sealed class PlanChangeTicket
    {
        public string SubscriptionId { get; set; }

        public string Basis { get; set; }

        public string PlanId { get; set; }

        public string PlanVersionId { get; set; }

        public string PriceId { get; set; }

        public decimal Amount { get; set; }

        public DateTime ProrationUtc { get; set; }

        public decimal Credit { get; set; }

        public decimal DueNow { get; set; }
    }
}
