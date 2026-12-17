using System.Security.Cryptography;
using System.Text;
using CrestApps.Core;
using CrestApps.OrchardCore.Agreements.Core.Services;
using CrestApps.OrchardCore.Agreements.Models;
using CrestApps.OrchardCore.Agreements.Services;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Invoicing.Services;
using CrestApps.OrchardCore.Parties.Models;
using Microsoft.Extensions.Logging;
using OrchardCore.Locking.Distributed;
using OrchardCore.Modules;
using YesSql;

namespace CrestApps.OrchardCore.Agreements.Billing;

/// <summary>
/// What the Agreements Billing bridge keeps on an agreement (in its <c>Properties</c>).
/// </summary>
public sealed class AgreementBillingState
{
    /// <summary>
    /// Gets or sets the recurring plan of each kind of recurring line the agreement bills, by the line's frequency and
    /// timing (<c>Month:Advance</c>, <c>Year:Arrears</c>...): a plan runs on its own schedule, so a yearly line is
    /// invoiced once a year, a quarterly one once a quarter.
    /// </summary>
    public Dictionary<string, string> RecurringPlans { get; set; } = new(StringComparer.Ordinal);

    /// <summary>
    /// Gets or sets every recurring plan the agreement has had, the current ones included, so the invoices of a plan
    /// that was replaced still count for the agreement.
    /// </summary>
    public List<string> PlanIds { get; set; } = [];
}

/// <summary>
/// The Agreements Billing bridge (plan M09 J): one Invoicing recurring plan per frequency and timing of an agreement's
/// recurring lines, kept in step with the agreement's state; each run reads the lines' quantities on the run day and
/// freezes them on the invoice; overage and due milestones become billable items keyed by their source, so each is
/// billed once. A plan belongs to the agreement that made it (its source); a copy or a renewal that carries another
/// agreement's plan ids never uses them.
/// </summary>
public sealed class AgreementBillingService
{
    /// <summary>
    /// The source type of the plans and billable items the bridge makes.
    /// </summary>
    public const string SourceType = "Agreement";

    private readonly IAgreementManager _agreements;
    private readonly IRecurringPlanManager _plans;
    private readonly IRecurringPlanService _planService;
    private readonly IBillableItemManager _billableItems;
    private readonly IInvoiceManager _invoices;
    private readonly IAgreementBalanceService _balances;
    private readonly IEnumerable<IAdditionQuantitySource> _sources;
    private readonly IEnumerable<IAgreementObserver> _observers;
    private readonly IDistributedLock _locks;
    private readonly ISession _session;
    private readonly IClock _clock;
    private readonly ILogger _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="AgreementBillingService"/> class.
    /// </summary>
    public AgreementBillingService(
        IAgreementManager agreements,
        IRecurringPlanManager plans,
        IRecurringPlanService planService,
        IBillableItemManager billableItems,
        IInvoiceManager invoices,
        IAgreementBalanceService balances,
        IEnumerable<IAdditionQuantitySource> sources,
        IEnumerable<IAgreementObserver> observers,
        IDistributedLock locks,
        ISession session,
        IClock clock,
        ILogger<AgreementBillingService> logger)
    {
        _agreements = agreements;
        _plans = plans;
        _planService = planService;
        _billableItems = billableItems;
        _invoices = invoices;
        _balances = balances;
        _sources = sources;
        _observers = observers;
        _locks = locks;
        _session = session;
        _clock = clock;
        _logger = logger;
    }

    /// <summary>
    /// Gives the key of the plan that bills a recurring line: its frequency and timing.
    /// </summary>
    /// <param name="addition">The line.</param>
    /// <returns>The key, such as <c>Month:Advance</c>.</returns>
    public static string PlanKeyOf(AgreementAddition addition)
    {
        ArgumentNullException.ThrowIfNull(addition);

        return addition.Frequency + ":" + addition.Timing;
    }

    /// <summary>
    /// Tells whether a recurring plan is the agreement's own: made by the bridge for that agreement.
    /// </summary>
    /// <param name="plan">The plan.</param>
    /// <param name="agreementId">The agreement.</param>
    /// <returns>Whether it is.</returns>
    public static bool IsOwnPlan(RecurringPlan plan, string agreementId)
        => plan is not null
            && string.Equals(plan.SourceType, SourceType, StringComparison.Ordinal)
            && string.Equals(plan.SourceId, agreementId, StringComparison.Ordinal);

    /// <summary>
    /// Keeps the agreement's recurring plans in step with it. An active agreement has one active plan per frequency and
    /// timing of its recurring lines (a paused plan is resumed; a plan that ended is replaced by a new one); a suspended
    /// or draft agreement's plans are paused; an expired or renewed agreement's plans make the invoices due within its
    /// term and then complete; a cancelled agreement's plans are cancelled; a plan whose lines were all removed is
    /// cancelled.
    /// </summary>
    /// <param name="agreement">The agreement.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The agreement's current plans.</returns>
    public async Task<IReadOnlyList<RecurringPlan>> SyncAsync(Agreement agreement, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(agreement);

        await using var locker = await _locks.AcquireLockAsync(LockOf(agreement.ItemId), TimeSpan.FromMinutes(1));

        // Read again inside the lock, from the database.
        _session.Detach(agreement, AgreementsConstants.CollectionName);

        if (await _agreements.FindByIdAsync(agreement.ItemId, cancellationToken) is not { } current)
        {
            return [];
        }

        agreement = current;

        var today = AgreementPeriods.DayOf(agreement, _clock.UtcNow);
        var stored = agreement.TryGet<AgreementBillingState>(out var found) ? found : new AgreementBillingState();
        var state = new AgreementBillingState();
        var plans = new Dictionary<string, RecurringPlan>(StringComparer.Ordinal);

        // Only the agreement's own plans: a copy or a renewal carries the plan ids of the agreement it came from.
        foreach (var (key, planId) in stored.RecurringPlans ?? [])
        {
            if (await FindOwnPlanAsync(planId, agreement.ItemId, cancellationToken) is { } plan)
            {
                plans[key] = plan;
            }
        }

        foreach (var planId in stored.PlanIds ?? [])
        {
            if (await FindOwnPlanAsync(planId, agreement.ItemId, cancellationToken) is not null && !state.PlanIds.Contains(planId))
            {
                state.PlanIds.Add(planId);
            }
        }

        var bills = agreement.Status == AgreementStatus.Active && agreement.Additions is { Count: > 0 } && !string.IsNullOrEmpty(agreement.AccountId);
        var groups = bills
            ? agreement.Additions.GroupBy(PlanKeyOf, StringComparer.Ordinal).ToDictionary(group => group.Key, group => group.ToList(), StringComparer.Ordinal)
            : [];
        var stop = new List<(string Key, RecurringPlan Plan)>();

        foreach (var (key, plan) in plans)
        {
            if (groups.ContainsKey(key))
            {
                continue;
            }

            stop.Add((key, plan));

            // A plan whose lines are gone is let go; one of an agreement that bills nothing now is kept to resume.
            if (!bills)
            {
                state.RecurringPlans[key] = plan.ItemId;
            }
        }

        var start = new List<RecurringPlan>();
        var stateChanged = false;
        var handover = bills ? await HandoverOfAsync(agreement, cancellationToken) : default;

        foreach (var (key, lines) in groups)
        {
            var plan = plans.GetValueOrDefault(key);
            var previous = plan;

            // A plan that ended can't run again: a new one bills from the next period it hasn't billed.
            if (plan is { Status: RecurringPlanStatus.Completed or RecurringPlanStatus.Canceled })
            {
                plan = null;
            }

            var first = lines[0];

            var created = plan is null;

            if (created)
            {
                // A renewal bills from its first day, so the days after the agreement it renews are billed without a gap;
                // another agreement from the period it is activated in.
                var renewal = handover.Predecessor is not null || !string.IsNullOrEmpty(agreement.ParentAgreementId);
                var from = AgreementAdditionCalculator.BillingDay(first, renewal || agreement.StartDate > today ? agreement.StartDate : today);

                if (previous?.Runs?.Any(run => run.Occurrence >= from) == true)
                {
                    from = AgreementAdditionCalculator.BillingDay(first, AgreementAdditionCalculator.PeriodOf(first.Frequency, from).End.AddDays(1));
                }

                plan = await _plans.NewAsync(cancellationToken: cancellationToken);
                plan.Name = $"{agreement.Number} {agreement.Name}".Trim();
                plan.Mode = RecurringPlanMode.Issue;
                plan.SourceType = SourceType;
                plan.SourceId = agreement.ItemId;
                plan.StartDate = from;
            }

            plan.Rule = RuleOf(first.Frequency, first.Timing);
            plan.EndDate = agreement.EndDate;

            // Billed at the end of each period, a line bills the part period its agreement ends in on the agreement's
            // last day.
            plan.RunsOnEndDate = first.Timing == AdditionTiming.Arrears;
            plan.Currency = agreement.Currency ?? plan.Currency;
            plan.BillTo ??= new DocumentParty();
            plan.BillTo.Party = new PartyRef(PartyKinds.Account, agreement.AccountId);
            plan.Lines = [.. await LinesAsync(agreement, lines, today, plan.NextRunDate ?? plan.StartDate, handover, cancellationToken)];

            // A new plan whose first period has nothing to bill (a renewal's first part period its predecessor billed
            // whole) starts with the next period.
            if (created && plan.Lines.Count == 0)
            {
                plan.StartDate = AgreementAdditionCalculator.BillingDay(first, AgreementAdditionCalculator.PeriodOf(first.Frequency, plan.StartDate).End.AddDays(1));
                plan.Lines = [.. await LinesAsync(agreement, lines, today, plan.StartDate, handover, cancellationToken)];
            }

            if (!ReferenceEquals(plan, previous))
            {
                await _plans.CreateAsync(plan, cancellationToken);
                stateChanged = true;
            }
            else
            {
                await _plans.UpdateAsync(plan, null, cancellationToken);
            }

            state.RecurringPlans[key] = plan.ItemId;

            if (!state.PlanIds.Contains(plan.ItemId))
            {
                state.PlanIds.Add(plan.ItemId);
            }

            start.Add(plan);
        }

        if (stateChanged || !SameState(stored, state))
        {
            agreement.Put(state);
            await _agreements.UpdateAsync(agreement, null, cancellationToken);
        }

        await _session.SaveChangesAsync(cancellationToken);

        foreach (var (key, plan) in stop)
        {
            await StopAsync(agreement, key, plan, today, cancellationToken);
        }

        var result = new List<RecurringPlan>();

        foreach (var plan in start)
        {
            var started = plan.Status switch
            {
                RecurringPlanStatus.Draft => await _planService.ActivateAsync(plan.ItemId, cancellationToken),
                RecurringPlanStatus.Paused => await _planService.ResumeAsync(plan.ItemId, today, cancellationToken),
                _ => null,
            };

            if (started is { Succeeded: false } && _logger.IsEnabled(LogLevel.Warning))
            {
                _logger.LogWarning("The recurring plan {PlanId} of the agreement {AgreementId} couldn't be started: {Errors}", plan.ItemId, agreement.ItemId, string.Join(" ", started.Errors));
            }

            result.Add(started?.Plan ?? plan);
        }

        return result;
    }

    /// <summary>
    /// Runs the agreement's recurring plans for a day: the lines' quantities are read on that day and frozen on the
    /// invoice; a plan makes one invoice per occurrence, so running a day twice invoices once.
    /// </summary>
    /// <param name="agreementId">The agreement.</param>
    /// <param name="runDate">The run day.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The plans' result, or <see langword="null"/> when the agreement has no plan.</returns>
    public async Task<RecurringPlanResult> RunAsync(string agreementId, DateOnly runDate, CancellationToken cancellationToken = default)
    {
        await using var locker = await _locks.AcquireLockAsync(LockOf(agreementId), TimeSpan.FromMinutes(1));

        if (await _agreements.FindByIdAsync(agreementId, cancellationToken) is not { } agreement
            || !agreement.TryGet<AgreementBillingState>(out var state)
            || state.RecurringPlans is not { Count: > 0 })
        {
            return null;
        }

        RecurringPlanResult result = null;

        foreach (var (key, planId) in state.RecurringPlans)
        {
            if (await FindOwnPlanAsync(planId, agreement.ItemId, cancellationToken) is not { Status: RecurringPlanStatus.Active } plan)
            {
                continue;
            }

            var run = await RunPlanAsync(agreement, key, plan, runDate, cancellationToken);

            result ??= new RecurringPlanResult();
            result.Plan ??= run.Plan;

            foreach (var invoice in run.Invoices)
            {
                result.Invoices.Add(invoice);
            }

            foreach (var error in run.Errors)
            {
                result.Errors.Add(error);
            }
        }

        return result;
    }

    /// <summary>
    /// Posts the overage of every closed period of the agreement's hours entitlements that names an overage rate, and the
    /// milestones due, as billable items keyed by their source: posting twice makes each once. Once the agreement has
    /// ended (expired, renewed or cancelled), its last period counts as closed, so its overage is billed too.
    /// </summary>
    /// <param name="agreementId">The agreement.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>How many billable items were made.</returns>
    public async Task<int> PostBillableAsync(string agreementId, CancellationToken cancellationToken = default)
    {
        await using var locker = await _locks.AcquireLockAsync(LockOf(agreementId), TimeSpan.FromMinutes(1));

        if (await _agreements.FindByIdAsync(agreementId, cancellationToken) is not { } agreement || string.IsNullOrEmpty(agreement.AccountId))
        {
            return 0;
        }

        var made = 0;
        var today = AgreementPeriods.DayOf(agreement, _clock.UtcNow);
        var ended = agreement.Status is AgreementStatus.Expired or AgreementStatus.Renewed or AgreementStatus.Canceled;

        // An agreement past its end is read on its last day, so its last period is found.
        var asOf = agreement.EndDate is { } end && end < today ? end : today;

        // The periods on the day, and the period before each periodic entitlement's current one, which may have just closed.
        var days = new List<DateOnly> { asOf };
        days.AddRange((agreement.Entitlements ?? [])
            .Where(entitlement => entitlement.Kind == EntitlementKind.Hours && entitlement.OverageRate is not null && entitlement.Period != EntitlementPeriod.Term)
            .Select(entitlement => EntitlementCalculator.CalendarPeriodOf(entitlement.Period, asOf).Start.AddDays(-1))
            .Where(day => day >= agreement.StartDate)
            .Distinct());
        var closed = new List<(AgreementEntitlement Entitlement, EntitlementPeriodBalance Period)>();

        foreach (var day in days)
        {
            foreach (var balance in await _balances.GetEntitlementBalancesAsync(agreement, day, cancellationToken))
            {
                if (balance.Entitlement.Kind == EntitlementKind.Hours && balance.Entitlement.OverageRate is not null)
                {
                    closed.AddRange(balance.Periods.Where(period => period.Overage > 0 && (ended || period.End is { } periodEnd && periodEnd < today)).Select(period => (balance.Entitlement, period)));
                }
            }
        }

        foreach (var (entitlement, period) in closed.DistinctBy(item => (item.Entitlement.Id, item.Period.Start)))
        {
            var key = $"overage:{agreement.ItemId}:{entitlement.Id}:{period.Start:yyyy-MM-dd}";
            var last = period.End is { } periodLast && periodLast <= asOf ? periodLast : asOf;

            if (await MakeOnceAsync(key, agreement, DocumentLineKind.Time, $"{agreement.Number} overage {period.Start:yyyy-MM-dd} to {last:yyyy-MM-dd}", Math.Round(period.Overage / 60m, 4), "h", entitlement.OverageRate.Value, last, cancellationToken, period.Start, last))
            {
                made++;
            }
        }

        foreach (var milestone in agreement.Milestones?.Where(milestone => milestone.Status == MilestoneStatus.Pending && milestone.DueDate is { } due && due <= today) ?? [])
        {
            var key = $"milestone:{agreement.ItemId}:{milestone.Id}";

            if (await MakeOnceAsync(key, agreement, DocumentLineKind.Service, $"{agreement.Number} {milestone.Name}", 1, null, milestone.Amount, milestone.DueDate.Value, cancellationToken))
            {
                made++;
            }

            milestone.Status = MilestoneStatus.Billable;
            milestone.BillableItemId = ItemIdOf(key);
            await _agreements.UpdateAsync(agreement, null, cancellationToken);

            foreach (var observer in _observers)
            {
                await observer.OnMilestoneBillableAsync(agreement, milestone, cancellationToken);
            }
        }

        await _session.SaveChangesAsync(cancellationToken);

        return made;
    }

    /// <summary>
    /// Gives the billable item id of a source key: the same key always gives the same id, so an item is made once.
    /// </summary>
    /// <param name="key">The key.</param>
    /// <returns>The id, 26 characters.</returns>
    public static string ItemIdOf(string key)
    {
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(key));
        const string alphabet = "0123456789abcdefghjkmnpqrstvwxyz";
        var id = new StringBuilder(26);

        for (var index = 0; index < 26; index++)
        {
            id.Append(alphabet[hash[index] % 32]);
        }

        return id.ToString();
    }

    /// <summary>
    /// Gives the schedule of the plan that bills lines of a frequency and timing: the first day of each calendar month,
    /// quarter or year in advance, the last day in arrears.
    /// </summary>
    /// <param name="frequency">The lines' frequency.</param>
    /// <param name="timing">The lines' timing.</param>
    /// <returns>The recurrence rule.</returns>
    public static string RuleOf(AdditionFrequency frequency, AdditionTiming timing)
    {
        var arrears = timing == AdditionTiming.Arrears;
        var day = arrears ? "-1" : "1";

        return frequency switch
        {
            AdditionFrequency.Quarter => "FREQ=MONTHLY;INTERVAL=3;BYMONTHDAY=" + day,
            AdditionFrequency.Year => "FREQ=YEARLY;BYMONTH=" + (arrears ? "12" : "1") + ";BYMONTHDAY=" + day,
            _ => "FREQ=MONTHLY;BYMONTHDAY=" + day,
        };
    }

    // A plan stops as the agreement's state says: paused while suspended or not yet active (to resume), the invoices due
    // within the term made once it expired or was renewed (the plan's end date completes it), cancelled when the
    // agreement is cancelled or the plan's lines were removed.
    private async Task StopAsync(Agreement agreement, string key, RecurringPlan plan, DateOnly today, CancellationToken cancellationToken)
    {
        RecurringPlanResult result = null;

        switch (agreement.Status)
        {
            case AgreementStatus.Expired or AgreementStatus.Renewed:
                if (plan.Status == RecurringPlanStatus.Active)
                {
                    var last = agreement.EndDate is { } end && end < today ? end : today;
                    result = await RunPlanAsync(agreement, key, plan, last, cancellationToken);
                }

                break;

            case AgreementStatus.Canceled or AgreementStatus.Active:
                if (plan.Status is not (RecurringPlanStatus.Canceled or RecurringPlanStatus.Completed))
                {
                    result = await _planService.CancelAsync(plan.ItemId, cancellationToken);
                }

                break;

            default:
                if (plan.Status == RecurringPlanStatus.Active)
                {
                    result = await _planService.PauseAsync(plan.ItemId, cancellationToken);
                }

                break;
        }

        if (result is { Succeeded: false } && _logger.IsEnabled(LogLevel.Warning))
        {
            _logger.LogWarning("The recurring plan {PlanId} of the agreement {AgreementId} couldn't follow its {Status} state: {Errors}", plan.ItemId, agreement.ItemId, agreement.Status, string.Join(" ", result.Errors));
        }
    }

    // Runs a plan up to the run day, one due run at a time: before each, the plan's lines (the agreement's lines of its
    // frequency and timing) are set for that run's period with the quantities of the run day, so each period bills its
    // own share. The lines are then set for the next run, which Invoicing's Recurring Invoices task may make.
    private async Task<RecurringPlanResult> RunPlanAsync(Agreement agreement, string key, RecurringPlan plan, DateOnly runDate, CancellationToken cancellationToken)
    {
        var lines = (agreement.Additions ?? []).Where(addition => string.Equals(PlanKeyOf(addition), key, StringComparison.Ordinal)).ToList();
        var handover = await HandoverOfAsync(agreement, cancellationToken);
        var result = new RecurringPlanResult { Plan = plan };

        for (var count = 0; count < MaxRunsPerCall && plan is { Status: RecurringPlanStatus.Active, NextRunDate: { } due } && due <= runDate; count++)
        {
            plan.Lines = [.. await LinesAsync(agreement, lines, runDate, due, handover, cancellationToken)];
            await _plans.UpdateAsync(plan, null, cancellationToken);
            await _session.SaveChangesAsync(cancellationToken);

            var run = await _planService.RunAsync(plan.ItemId, due, cancellationToken);

            foreach (var invoice in run.Invoices)
            {
                result.Invoices.Add(invoice);
            }

            foreach (var error in run.Errors)
            {
                result.Errors.Add(error);
            }

            plan = run.Plan ?? plan;
            result.Plan = plan;

            if (!run.Succeeded || plan.NextRunDate == due)
            {
                return result;
            }
        }

        if (plan is { Status: RecurringPlanStatus.Active, NextRunDate: { } next })
        {
            plan.Lines = [.. await LinesAsync(agreement, lines, runDate, next, handover, cancellationToken)];
            await _plans.UpdateAsync(plan, null, cancellationToken);
            await _session.SaveChangesAsync(cancellationToken);
        }

        return result;
    }

    // Who bills the period an agreement hands over in: whether the agreement has a renewal (not cancelled), which bills
    // that period when it isn't billed by days, and the agreement this one renews.
    private async Task<Handover> HandoverOfAsync(Agreement agreement, CancellationToken cancellationToken)
    {
        var renewed = !string.IsNullOrEmpty(agreement.RenewedById)
            && await _agreements.FindByIdAsync(agreement.RenewedById, cancellationToken) is { } renewal
            && renewal.Status != AgreementStatus.Canceled;
        var predecessor = string.IsNullOrEmpty(agreement.ParentAgreementId)
            ? null
            : await _agreements.FindByIdAsync(agreement.ParentAgreementId, cancellationToken);

        return new Handover(renewed, predecessor);
    }

    // Whether the agreement a renewal renews invoiced a line for a period: its plans' runs in the period made an invoice,
    // not voided, with that line.
    private async Task<bool> BilledByAsync(Agreement predecessor, AgreementAddition addition, DateOnly periodStart, DateOnly periodEnd, CancellationToken cancellationToken)
    {
        if (!predecessor.TryGet<AgreementBillingState>(out var state))
        {
            return false;
        }

        var sourceId = predecessor.ItemId + ":" + addition.Id;

        foreach (var planId in state.PlanIds ?? [])
        {
            if (await FindOwnPlanAsync(planId, predecessor.ItemId, cancellationToken) is not { } plan)
            {
                continue;
            }

            foreach (var run in plan.Runs.Where(run => run.Occurrence >= periodStart && run.Occurrence <= periodEnd && !string.IsNullOrEmpty(run.InvoiceId)))
            {
                if (await _invoices.FindByIdAsync(run.InvoiceId, cancellationToken) is { } invoice
                    && invoice.Status != InvoiceStatus.Void
                    && invoice.Lines.Any(line => string.Equals(line.SourceType, SourceType, StringComparison.Ordinal) && string.Equals(line.SourceId, sourceId, StringComparison.Ordinal)))
                {
                    return true;
                }
            }
        }

        return false;
    }

    private async Task<RecurringPlan> FindOwnPlanAsync(string planId, string agreementId, CancellationToken cancellationToken)
        => string.IsNullOrEmpty(planId) || await _plans.FindByIdAsync(planId, cancellationToken) is not { } plan || !IsOwnPlan(plan, agreementId)
            ? null
            : plan;

    // At most this many runs of a plan in one call, as Invoicing's own sweep.
    private const int MaxRunsPerCall = 12;

    private readonly record struct Handover(bool Renewed, Agreement Predecessor);

    private static bool SameState(AgreementBillingState left, AgreementBillingState right)
        => (left.RecurringPlans?.Count ?? 0) == right.RecurringPlans.Count
            && right.RecurringPlans.All(pair => left.RecurringPlans.TryGetValue(pair.Key, out var id) && id == pair.Value)
            && (left.PlanIds ?? []).SequenceEqual(right.PlanIds, StringComparer.Ordinal);

    private static string LockOf(string agreementId)
        => "Agreements.Billing." + agreementId;

    // An overage item names its period: billing review decides there whether the period's time is billed by the total or
    // by the entries time posting billed one by one, so an hour is billed once (plan M17).
    private async Task<bool> MakeOnceAsync(string key, Agreement agreement, DocumentLineKind kind, string description, decimal quantity, string unit, decimal unitPrice, DateOnly date, CancellationToken cancellationToken, DateOnly? periodStart = null, DateOnly? periodEnd = null)
    {
        var id = ItemIdOf(key);

        if (await _billableItems.FindByIdAsync(id, cancellationToken) is not null)
        {
            return false;
        }

        var item = await _billableItems.NewAsync(cancellationToken: cancellationToken);
        item.ItemId = id;
        item.Party = new PartyRef(PartyKinds.Account, agreement.AccountId);
        item.Kind = kind;
        item.Date = date;
        item.Description = description;
        item.Quantity = quantity;
        item.Unit = unit;
        item.UnitCost = unitPrice;
        item.MarkupPercent = 0;
        item.Currency = agreement.Currency;
        item.SourceType = SourceType;
        item.SourceId = agreement.ItemId;
        item.AgreementId = agreement.ItemId;
        item.PeriodStart = periodStart;
        item.PeriodEnd = periodEnd;

        var validation = await _billableItems.ValidateAsync(item, cancellationToken);

        if (!validation.Succeeded)
        {
            if (_logger.IsEnabled(LogLevel.Warning))
            {
                _logger.LogWarning("The billable item {Key} of the agreement {AgreementId} couldn't be made: {Errors}", key, agreement.ItemId, string.Join(" ", validation.Errors.Select(error => error.ErrorMessage)));
            }

            return false;
        }

        await _billableItems.CreateAsync(item, cancellationToken);

        return true;
    }

    // A plan's lines on a run day: each recurring line with its quantity read that day; a line whose source can't tell
    // is left out of the run (only that line) and reported.
    private async Task<List<DocumentLine>> LinesAsync(Agreement agreement, IEnumerable<AgreementAddition> additions, DateOnly runDate, DateOnly periodDay, Handover handover, CancellationToken cancellationToken)
    {
        var lines = new List<DocumentLine>();

        foreach (var addition in additions)
        {
            var quantity = await AgreementAdditionCalculator.ReadQuantityAsync(agreement, addition, runDate, _sources, cancellationToken);

            if (quantity is null)
            {
                if (_logger.IsEnabled(LogLevel.Warning))
                {
                    _logger.LogWarning("The quantity of the line {AdditionId} of the agreement {AgreementId} couldn't be read on {RunDate}; the line is left out of this run.", addition.Id, agreement.ItemId, runDate);
                }

                continue;
            }

            var charge = AgreementAdditionCalculator.Charge(agreement, addition, periodDay, quantity.Value, handover.Renewed);

            if (charge is null || charge.Quantity <= 0)
            {
                continue;
            }

            // A renewal's first part period, billed whole, is the renewal's, unless the agreement it renews billed it
            // already (it was billed before the renewal was made): a period is billed once.
            if (addition.ProRata != AdditionProRata.Daily
                && handover.Predecessor is { } predecessor
                && agreement.StartDate > charge.PeriodStart
                && agreement.StartDate <= charge.PeriodEnd
                && await BilledByAsync(predecessor, addition, charge.PeriodStart, charge.PeriodEnd, cancellationToken))
            {
                continue;
            }

            lines.Add(new DocumentLine
            {
                Id = addition.Id,
                Kind = DocumentLineKind.Service,
                ProductId = addition.ProductId,
                Name = addition.Description,
                Quantity = charge.Quantity,
                UnitPrice = charge.Share == 1 ? addition.UnitPrice : Math.Round(charge.Amount / charge.Quantity, 4, MidpointRounding.AwayFromZero),
                ServiceStart = charge.PeriodStart,
                ServiceEnd = charge.PeriodEnd,
                SourceType = SourceType,
                SourceId = agreement.ItemId + ":" + addition.Id,
            });
        }

        return lines;
    }
}
