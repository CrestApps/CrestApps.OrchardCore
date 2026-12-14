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
    /// Gets or sets the agreement's recurring plan.
    /// </summary>
    public string RecurringPlanId { get; set; }
}

/// <summary>
/// The Agreements Billing bridge (plan M09 J): one Invoicing recurring plan per agreement with recurring lines, kept in
/// step with the agreement; each run reads the lines' quantities on the run day and freezes them on the invoice; overage
/// and due milestones become billable items keyed by their source, so each is billed once.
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
        _balances = balances;
        _sources = sources;
        _observers = observers;
        _locks = locks;
        _session = session;
        _clock = clock;
        _logger = logger;
    }

    /// <summary>
    /// Keeps the agreement's recurring plan in step with it: an active agreement with recurring lines has exactly one
    /// active plan with those lines; any other agreement's plan is paused.
    /// </summary>
    /// <param name="agreement">The agreement.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The plan, or <see langword="null"/> when the agreement bills nothing.</returns>
    public async Task<RecurringPlan> SyncAsync(Agreement agreement, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(agreement);

        await using var locker = await _locks.AcquireLockAsync("Agreements.Billing." + agreement.ItemId, TimeSpan.FromMinutes(1));

        var state = agreement.TryGet<AgreementBillingState>(out var found) ? found : new AgreementBillingState();
        var plan = string.IsNullOrEmpty(state.RecurringPlanId) ? null : await _plans.FindByIdAsync(state.RecurringPlanId, cancellationToken);
        var bills = agreement.Status == AgreementStatus.Active && agreement.Additions is { Count: > 0 } && !string.IsNullOrEmpty(agreement.AccountId);

        if (!bills)
        {
            if (plan is { Status: RecurringPlanStatus.Active })
            {
                await _planService.PauseAsync(plan.ItemId, cancellationToken);
            }

            return plan;
        }

        var first = agreement.Additions[0];
        var today = AgreementPeriods.DayOf(agreement, _clock.UtcNow);

        if (plan is null)
        {
            plan = await _plans.NewAsync(cancellationToken: cancellationToken);
            plan.Name = $"{agreement.Number} {agreement.Name}".Trim();
            plan.Mode = RecurringPlanMode.Issue;
            plan.SourceType = SourceType;
            plan.SourceId = agreement.ItemId;
            plan.StartDate = AgreementAdditionCalculator.BillingDay(first, agreement.StartDate > today ? agreement.StartDate : today);
        }

        plan.Rule = RuleOf(first);
        plan.EndDate = agreement.EndDate;
        plan.Currency = agreement.Currency ?? plan.Currency;
        plan.BillTo ??= new DocumentParty();
        plan.BillTo.Party = new PartyRef(PartyKinds.Account, agreement.AccountId);
        plan.Lines = [.. await LinesAsync(agreement, plan.StartDate, plan.StartDate, cancellationToken)];

        if (string.IsNullOrEmpty(state.RecurringPlanId))
        {
            await _plans.CreateAsync(plan, cancellationToken);
            state.RecurringPlanId = plan.ItemId;
            agreement.Put(state);
            await _agreements.UpdateAsync(agreement, null, cancellationToken);
        }
        else
        {
            await _plans.UpdateAsync(plan, null, cancellationToken);
        }

        await _session.SaveChangesAsync(cancellationToken);

        if (plan.Status != RecurringPlanStatus.Active)
        {
            var result = await _planService.ActivateAsync(plan.ItemId, cancellationToken);

            if (!result.Succeeded && _logger.IsEnabled(LogLevel.Warning))
            {
                _logger.LogWarning("The recurring plan of the agreement {AgreementId} couldn't be activated: {Errors}", agreement.ItemId, string.Join(" ", result.Errors));
            }
        }

        return plan;
    }

    /// <summary>
    /// Runs the agreement's recurring plan for a day: the lines' quantities are read on that day and frozen on the
    /// invoice; the plan makes one invoice per occurrence, so running a day twice invoices once.
    /// </summary>
    /// <param name="agreementId">The agreement.</param>
    /// <param name="runDate">The run day.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The plan's result, or <see langword="null"/> when the agreement has no plan.</returns>
    public async Task<RecurringPlanResult> RunAsync(string agreementId, DateOnly runDate, CancellationToken cancellationToken = default)
    {
        if (await _agreements.FindByIdAsync(agreementId, cancellationToken) is not { } agreement
            || !agreement.TryGet<AgreementBillingState>(out var state)
            || string.IsNullOrEmpty(state.RecurringPlanId)
            || await _plans.FindByIdAsync(state.RecurringPlanId, cancellationToken) is not { } plan)
        {
            return null;
        }

        await using var locker = await _locks.AcquireLockAsync("Agreements.Billing." + agreement.ItemId, TimeSpan.FromMinutes(1));

        plan.Lines = [.. await LinesAsync(agreement, runDate, plan.NextRunDate ?? runDate, cancellationToken)];
        await _plans.UpdateAsync(plan, null, cancellationToken);
        await _session.SaveChangesAsync(cancellationToken);

        return await _planService.RunAsync(plan.ItemId, runDate, cancellationToken);
    }

    /// <summary>
    /// Posts the overage of every closed period of the agreement's hours entitlements that names an overage rate, and the
    /// milestones due, as billable items keyed by their source: posting twice makes each once.
    /// </summary>
    /// <param name="agreementId">The agreement.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>How many billable items were made.</returns>
    public async Task<int> PostBillableAsync(string agreementId, CancellationToken cancellationToken = default)
    {
        await using var locker = await _locks.AcquireLockAsync("Agreements.Billing." + agreementId, TimeSpan.FromMinutes(1));

        if (await _agreements.FindByIdAsync(agreementId, cancellationToken) is not { } agreement || string.IsNullOrEmpty(agreement.AccountId))
        {
            return 0;
        }

        var made = 0;
        var today = AgreementPeriods.DayOf(agreement, _clock.UtcNow);

        // Today's periods, and the period before each periodic entitlement's current one, which may have just closed.
        var days = new List<DateOnly> { today };
        days.AddRange((agreement.Entitlements ?? [])
            .Where(entitlement => entitlement.Kind == EntitlementKind.Hours && entitlement.OverageRate is not null && entitlement.Period != EntitlementPeriod.Term)
            .Select(entitlement => EntitlementCalculator.CalendarPeriodOf(entitlement.Period, today).Start.AddDays(-1))
            .Where(day => day >= agreement.StartDate)
            .Distinct());
        var closed = new List<(AgreementEntitlement Entitlement, EntitlementPeriodBalance Period)>();

        foreach (var day in days)
        {
            foreach (var balance in await _balances.GetEntitlementBalancesAsync(agreement, day, cancellationToken))
            {
                if (balance.Entitlement.Kind == EntitlementKind.Hours && balance.Entitlement.OverageRate is not null)
                {
                    closed.AddRange(balance.Periods.Where(period => period.Overage > 0 && period.End is { } end && end < today).Select(period => (balance.Entitlement, period)));
                }
            }
        }

        foreach (var (entitlement, period) in closed)
        {
            var key = $"overage:{agreement.ItemId}:{entitlement.Id}:{period.Start:yyyy-MM-dd}";

            if (await MakeOnceAsync(key, agreement, DocumentLineKind.Time, $"{agreement.Number} overage {period.Start:yyyy-MM-dd} to {period.End:yyyy-MM-dd}", Math.Round(period.Overage / 60m, 4), "h", entitlement.OverageRate.Value, period.End.Value, cancellationToken, period.Start, period.End))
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

    // The plan's lines on a run day: each recurring line with its quantity read that day; a line whose source can't tell
    // is left out of the run (only that line) and reported.
    private async Task<List<DocumentLine>> LinesAsync(Agreement agreement, DateOnly runDate, DateOnly periodDay, CancellationToken cancellationToken)
    {
        var lines = new List<DocumentLine>();

        foreach (var addition in agreement.Additions ?? [])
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

            var charge = AgreementAdditionCalculator.Charge(agreement, addition, periodDay, quantity.Value);

            if (charge is null || charge.Quantity <= 0)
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

    private static string RuleOf(AgreementAddition addition)
    {
        var day = addition.Timing == AdditionTiming.Arrears ? "-1" : "1";

        return addition.Frequency switch
        {
            AdditionFrequency.Quarter => "FREQ=MONTHLY;INTERVAL=3;BYMONTHDAY=" + day,
            AdditionFrequency.Year => "FREQ=YEARLY;BYMONTHDAY=" + day,
            _ => "FREQ=MONTHLY;BYMONTHDAY=" + day,
        };
    }
}
