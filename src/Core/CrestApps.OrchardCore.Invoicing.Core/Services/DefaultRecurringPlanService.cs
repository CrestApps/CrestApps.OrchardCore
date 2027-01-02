using System.Globalization;
using System.Text.RegularExpressions;
using CrestApps.OrchardCore.Calendars;
using CrestApps.OrchardCore.Calendars.Recurrence;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Invoicing.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging;
using NodaTime;
using OrchardCore;
using OrchardCore.Locking.Distributed;
using OrchardCore.Modules;
using OrchardCore.Settings;
using YesSql;
using IClock = OrchardCore.Modules.IClock;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.Invoicing.Core.Services;

/// <summary>
/// The default <see cref="IRecurringPlanService"/>. A run makes one invoice per occurrence, found again by its source
/// (<c>RecurringPlan</c>, <c>{planId}:{occurrence}</c>), so a run repeated after a failure never makes a second one.
/// </summary>
public sealed partial class DefaultRecurringPlanService : IRecurringPlanService
{
    /// <summary>
    /// The prefix of the lock a plan command takes.
    /// </summary>
    public const string LockPrefix = "Invoicing:RecurringPlan:";

    private const int MaxRunsPerPlanPerSweep = 12;
    private const int PlansPerSweep = 100;

    private static readonly TimeSpan _lockTimeout = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan _lockExpiration = TimeSpan.FromMinutes(5);

    private readonly IRecurringPlanStore _store;
    private readonly IInvoiceManager _invoices;
    private readonly IDocumentCalculator _calculator;
    private readonly IDistributedLock _distributedLock;
    private readonly ISession _session;
    private readonly ISiteService _siteService;
    private readonly IClock _clock;
    private readonly IServiceProvider _serviceProvider;
    private readonly ILogger _logger;

    internal readonly IStringLocalizer S;

    public DefaultRecurringPlanService(
        IRecurringPlanStore store,
        IInvoiceManager invoices,
        IDocumentCalculator calculator,
        IDistributedLock distributedLock,
        ISession session,
        ISiteService siteService,
        IClock clock,
        IServiceProvider serviceProvider,
        ILogger<DefaultRecurringPlanService> logger,
        IStringLocalizer<DefaultRecurringPlanService> stringLocalizer)
    {
        _store = store;
        _invoices = invoices;
        _calculator = calculator;
        _distributedLock = distributedLock;
        _session = session;
        _siteService = siteService;
        _clock = clock;
        _serviceProvider = serviceProvider;
        _logger = logger;
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public Task<RecurringPlanResult> ActivateAsync(string planId, CancellationToken cancellationToken = default)
        => WithPlanAsync(planId, (plan, result) =>
        {
            if (plan.Status == RecurringPlanStatus.Active)
            {
                return Task.CompletedTask;
            }

            if (plan.Status != RecurringPlanStatus.Draft)
            {
                result.Fail(S["Only a draft plan can be started."]);

                return Task.CompletedTask;
            }

            // A draft may be saved half done; one that runs must have something to bill and someone to bill.
            if ((plan.Lines?.Count ?? 0) == 0 && (plan.UsageCharges?.Count ?? 0) == 0)
            {
                result.Fail(S["Add at least one line or usage charge before starting the plan."]);
            }

            if ((plan.BillTo is null || plan.BillTo.Party.IsEmpty) && string.IsNullOrWhiteSpace(plan.BillTo?.Contact?.Name) && string.IsNullOrWhiteSpace(plan.BillTo?.Contact?.Email))
            {
                result.Fail(S["Choose who the plan bills, or give a name and e-mail, before starting it."]);
            }

            if (!result.Succeeded)
            {
                return Task.CompletedTask;
            }

            var first = Next(plan, after: null);

            if (first is null)
            {
                result.Fail(S["The plan's schedule has no run within its end."]);

                return Task.CompletedTask;
            }

            plan.Status = RecurringPlanStatus.Active;
            plan.NextRunDate = first;

            return Task.CompletedTask;
        }, cancellationToken);

    /// <inheritdoc/>
    public Task<RecurringPlanResult> PauseAsync(string planId, CancellationToken cancellationToken = default)
        => WithPlanAsync(planId, (plan, result) =>
        {
            if (plan.Status != RecurringPlanStatus.Active)
            {
                result.Fail(S["Only an active plan can be paused."]);

                return Task.CompletedTask;
            }

            plan.Status = RecurringPlanStatus.Paused;

            return Task.CompletedTask;
        }, cancellationToken);

    /// <inheritdoc/>
    public Task<RecurringPlanResult> ResumeAsync(string planId, DateOnly today, CancellationToken cancellationToken = default)
        => WithPlanAsync(planId, (plan, result) =>
        {
            if (plan.Status != RecurringPlanStatus.Paused)
            {
                result.Fail(S["Only a paused plan can be resumed."]);

                return Task.CompletedTask;
            }

            // The runs missed while paused are skipped: the plan carries on from today.
            var next = plan.NextRunDate is { } due && due >= today ? due : Next(plan, after: today.AddDays(-1));

            plan.NextRunDate = next;
            plan.Status = next is null ? RecurringPlanStatus.Completed : RecurringPlanStatus.Active;

            return Task.CompletedTask;
        }, cancellationToken);

    /// <inheritdoc/>
    public Task<RecurringPlanResult> CancelAsync(string planId, CancellationToken cancellationToken = default)
        => WithPlanAsync(planId, (plan, result) =>
        {
            if (plan.Status == RecurringPlanStatus.Canceled)
            {
                return Task.CompletedTask;
            }

            plan.Status = RecurringPlanStatus.Canceled;
            plan.NextRunDate = null;

            return Task.CompletedTask;
        }, cancellationToken);

    /// <inheritdoc/>
    public Task<RecurringPlanResult> RunAsync(string planId, DateOnly today, CancellationToken cancellationToken = default)
        => WithPlanAsync(planId, async (plan, result) =>
        {
            if (plan.Status != RecurringPlanStatus.Active)
            {
                result.Fail(S["Only an active plan makes invoices."]);

                return;
            }

            // Left as it is, its run still due, so nothing is lost while the feature is off.
            if (!HasSource(plan))
            {
                result.Fail(S["The feature that decides what this plan bills is off, so its runs wait until it is on again."]);

                return;
            }

            var settings = await _siteService.GetSettingsAsync<InvoicingSettings>();

            for (var run = 0; run < MaxRunsPerPlanPerSweep && plan.NextRunDate is { } occurrence && occurrence <= today; run++)
            {
                await RunOccurrenceAsync(plan, occurrence, settings, result, cancellationToken);

                plan.NextRunDate = Next(plan, after: occurrence);

                if (plan.NextRunDate is null)
                {
                    plan.Status = RecurringPlanStatus.Completed;
                }
            }
        }, cancellationToken);

    /// <inheritdoc/>
    public IReadOnlyList<DateOnly> GetUpcoming(RecurringPlan plan, int count)
    {
        ArgumentNullException.ThrowIfNull(plan);

        var upcoming = new List<DateOnly>();
        var from = plan.Status == RecurringPlanStatus.Draft ? Next(plan, after: null) : plan.NextRunDate;

        while (from is { } date && upcoming.Count < count)
        {
            upcoming.Add(date);
            from = Next(plan, after: date);
        }

        return upcoming;
    }

    private readonly List<Func<IRecurringPlanObserver, Task>> _pending = [];

    // Runs one command under the plan's lock, saves the plan, and tells the observers what the runs did.
    private async Task<RecurringPlanResult> WithPlanAsync(string planId, Func<RecurringPlan, RecurringPlanResult, Task> command, CancellationToken cancellationToken)
    {
        var result = new RecurringPlanResult();

        if (string.IsNullOrEmpty(planId))
        {
            return result.Fail(S["The plan could not be found."]);
        }

        var (locker, locked) = await _distributedLock.TryAcquireLockAsync(LockPrefix + planId, _lockTimeout, _lockExpiration);

        if (!locked)
        {
            return result.Fail(S["This plan is busy. Try again in a moment."]);
        }

        await using var _ = locker;

        var plan = await _store.FindByIdAsync(planId, cancellationToken);

        if (plan is null)
        {
            return result.Fail(S["The plan could not be found."]);
        }

        result.Plan = plan;
        _pending.Clear();

        try
        {
            await command(plan, result);
        }
        catch (ConcurrencyException)
        {
            // Someone else billed or changed what the run bills meanwhile: nothing was saved, and the run is still due.
            await _session.CancelAsync();
            _pending.Clear();

            return result.Fail(S["What this plan bills was changed by someone else meanwhile. Try again."]);
        }
        catch
        {
            // What the command left unsaved is dropped: the caller, such as the sweep, goes on with the same session.
            await _session.CancelAsync();
            _pending.Clear();

            throw;
        }

        if (!result.Succeeded && result.Invoices.Count == 0 && _pending.Count == 0)
        {
            return result;
        }

        plan.ModifiedUtc = _clock.UtcNow;

        try
        {
            await _store.UpdateAsync(plan, cancellationToken);
            await _session.SaveChangesAsync(cancellationToken);
        }
        catch (ConcurrencyException)
        {
            await _session.CancelAsync();

            return result.Fail(S["This plan was changed by someone else meanwhile. Reload it and try again."]);
        }

        foreach (var notify in _pending.ToArray())
        {
            foreach (var observer in _serviceProvider.GetServices<IRecurringPlanObserver>())
            {
                try
                {
                    await notify(observer);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    _logger.LogError(ex, "A recurring plan observer '{Observer}' failed on plan '{PlanId}'.", observer.GetType().FullName, plan.ItemId);
                }
            }
        }

        _pending.Clear();

        return result;
    }

    /// <summary>
    /// The first occurrence of the plan's schedule on or after a day, within its end date and number of runs.
    /// </summary>
    public static DateOnly? NextOnOrAfter(RecurringPlan plan, DateOnly day)
    {
        ArgumentNullException.ThrowIfNull(plan);

        return Next(plan, after: day.AddDays(-1));
    }

    // The first occurrence after a day (or the first of all), within the plan's end date and number of runs.
    internal static DateOnly? Next(RecurringPlan plan, DateOnly? after)
    {
        if (!RecurrenceRule.TryParse(plan.Rule, out var rule, out _))
        {
            return null;
        }

        var index = 0;

        foreach (var occurrence in RecurrenceExpander.GetOccurrences(rule, LocalDate.FromDateOnly(plan.StartDate).AtMidnight(), DateTimeZone.Utc))
        {
            var date = occurrence.Date.ToDateOnly();
            index++;

            if (plan.MaxRuns is { } max && index > max || plan.EndDate is { } end && date > end)
            {
                return null;
            }

            if (after is null || date > after.Value)
            {
                return date;
            }

            if (index > RecurrenceExpander.MaxPeriods)
            {
                return null;
            }
        }

        return null;
    }

    // The occurrence of the plan's schedule before a day, or nothing for its first.
    private static DateOnly? Previous(RecurringPlan plan, DateOnly occurrence)
    {
        if (!RecurrenceRule.TryParse(plan.Rule, out var rule, out _))
        {
            return null;
        }

        DateOnly? previous = null;
        var index = 0;

        foreach (var item in RecurrenceExpander.GetOccurrences(rule, LocalDate.FromDateOnly(plan.StartDate).AtMidnight(), DateTimeZone.Utc))
        {
            var date = item.Date.ToDateOnly();

            if (date >= occurrence || ++index > RecurrenceExpander.MaxPeriods)
            {
                break;
            }

            previous = date;
        }

        return previous;
    }

    private static int CountOccurrencesThrough(RecurringPlan plan, DateOnly occurrence)
    {
        if (!RecurrenceRule.TryParse(plan.Rule, out var rule, out _))
        {
            return 1;
        }

        var index = 0;

        foreach (var item in RecurrenceExpander.GetOccurrences(rule, LocalDate.FromDateOnly(plan.StartDate).AtMidnight(), DateTimeZone.Utc))
        {
            index++;

            if (item.Date.ToDateOnly() >= occurrence || index > RecurrenceExpander.MaxPeriods)
            {
                break;
            }
        }

        return index;
    }

    // The period an occurrence bills: up to the day before the next occurrence of the rule, or the day itself.
    private static DateOnly PeriodEnd(RecurringPlan plan, DateOnly occurrence)
    {
        if (!RecurrenceRule.TryParse(plan.Rule, out var rule, out _))
        {
            return occurrence;
        }

        foreach (var item in RecurrenceExpander.GetOccurrences(rule, LocalDate.FromDateOnly(plan.StartDate).AtMidnight(), DateTimeZone.Utc))
        {
            var date = item.Date.ToDateOnly();

            if (date > occurrence)
            {
                return date.AddDays(-1);
            }
        }

        return occurrence;
    }

    private static decimal PriceFactor(RecurringPlan plan, int occurrenceIndex)
    {
        if (plan.PriceIncreasePercent is not > 0m || plan.PriceIncreaseEveryRuns is not > 0)
        {
            return 1m;
        }

        var rises = (occurrenceIndex - 1) / plan.PriceIncreaseEveryRuns.Value;
        var factor = 1m;

        for (var i = 0; i < rises; i++)
        {
            factor *= 1m + (plan.PriceIncreasePercent.Value / 100m);
        }

        return factor;
    }

    /// <summary>
    /// Writes the period into text: <c>{{ period.start }}</c>, <c>{{ period.end }}</c>, <c>{{ period.month }}</c> (the
    /// month's name), <c>{{ period.year }}</c>, and <c>{{ period.start | date: "MMMM yyyy" }}</c> with a .NET date format.
    /// </summary>
    public static string RenderPeriod(string text, DateOnly start, DateOnly end)
    {
        if (string.IsNullOrEmpty(text) || !text.Contains("{{", StringComparison.Ordinal))
        {
            return text;
        }

        var culture = CultureInfo.CurrentCulture;

        return PeriodPlaceholder().Replace(text, match =>
        {
            var date = match.Groups["part"].Value switch
            {
                "start" or "month" or "year" => start,
                "end" => end,
                _ => (DateOnly?)null,
            };

            if (date is null)
            {
                return match.Value;
            }

            if (match.Groups["format"].Success)
            {
                return date.Value.ToString(match.Groups["format"].Value, culture);
            }

            return match.Groups["part"].Value switch
            {
                "month" => date.Value.ToString("MMMM", culture),
                "year" => date.Value.Year.ToString(CultureInfo.InvariantCulture),
                _ => date.Value.ToString("d", culture),
            };
        });
    }

    [GeneratedRegex("""\{\{\s*period\.(?<part>start|end|month|year)\s*(\|\s*date:\s*["'](?<format>[^"']+)["']\s*)?\}\}""")]
    private static partial Regex PeriodPlaceholder();
}
