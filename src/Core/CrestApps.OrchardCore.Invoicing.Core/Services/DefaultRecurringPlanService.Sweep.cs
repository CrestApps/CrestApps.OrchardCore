using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Invoicing.Services;
using CrestApps.OrchardCore.YesSql.Core.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace CrestApps.OrchardCore.Invoicing.Core.Services;

// The plans a sweep runs, and the records that decide what some of them bill.
public sealed partial class DefaultRecurringPlanService
{
    /// <inheritdoc/>
    public async Task<int> RunDueAsync(DateOnly today, CancellationToken cancellationToken = default)
    {
        var made = 0;

        foreach (var plan in await ListDueAsync(today, PlansPerSweep, cancellationToken))
        {
            try
            {
                // Each in a unit of work of its own: one that fails cancels its session, in which nothing more is saved. What
                // its observers write after the run, such as webhooks to deliver, is saved with it.
                var result = await UnitOfWork.RunAsync(_serviceProvider, services => services.GetRequiredService<IRecurringPlanService>().RunAsync(plan.ItemId, today, cancellationToken));

                made += result.Invoices.Count;
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _logger.LogError(ex, "The runs of recurring plan '{PlanId}' failed.", plan.ItemId);
            }
        }

        return made;
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyList<RecurringPlan>> ListDueAsync(DateOnly today, int max, CancellationToken cancellationToken = default)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(max, 1);

        // Plans whose source is off stay due, so this looks past them.
        for (var take = max; ; take *= 2)
        {
            var due = await _store.ListDueAsync(today, take, cancellationToken);
            var runnable = due.Where(HasSource).Take(max).ToList();

            if (runnable.Count == max || due.Count < take)
            {
                return runnable;
            }
        }
    }

    private bool HasSource(RecurringPlan plan)
        => string.IsNullOrEmpty(plan.Source) || FindSource(plan) is not null;

    private IRecurringPlanSource FindSource(RecurringPlan plan)
        => string.IsNullOrEmpty(plan.Source)
            ? null
            : _serviceProvider.GetServices<IRecurringPlanSource>().FirstOrDefault(source => string.Equals(source.Name, plan.Source, StringComparison.Ordinal));
}
