using CrestApps.Core;
using CrestApps.OrchardCore.Banking.AchOrigination.Core.Services;
using CrestApps.OrchardCore.Banking.BankDebits.Models;
using CrestApps.OrchardCore.Banking.BankDebits.Services;
using CrestApps.OrchardCore.WorkQueues;
using CrestApps.OrchardCore.YesSql.Core.WorkQueues;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Environment.Shell.Scope;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Banking.BankDebits.Core.Services;

/// <summary>
/// Saves a changed debit together with the observers to tell of it, so none is lost when the site stops in between.
/// </summary>
public sealed class BankDebitChanges
{
    private readonly IBankDebitStore _store;
    private readonly ILeasedWorkQueue<BankDebitWork> _queue;
    private readonly IServiceProvider _services;
    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly IClock _clock;
    private readonly List<string> _added = [];

    /// <summary>
    /// Initializes a new instance of the <see cref="BankDebitChanges"/> class.
    /// </summary>
    /// <param name="store">The debits.</param>
    /// <param name="queue">The observers to tell.</param>
    /// <param name="services">The services the observers are read from when needed: they may use the debits themselves.</param>
    /// <param name="httpContextAccessor">The signed-in person.</param>
    /// <param name="clock">The clock.</param>
    public BankDebitChanges(
        IBankDebitStore store,
        ILeasedWorkQueue<BankDebitWork> queue,
        IServiceProvider services,
        IHttpContextAccessor httpContextAccessor,
        IClock clock)
    {
        _store = store;
        _queue = queue;
        _services = services;
        _httpContextAccessor = httpContextAccessor;
        _clock = clock;
    }

    /// <summary>
    /// Adds the change to the unit of work.
    /// </summary>
    /// <param name="debit">The debit.</param>
    /// <param name="kind">What happened.</param>
    /// <param name="isNew">Whether it is saved for the first time.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    public async Task SaveAsync(BankDebit debit, BankDebitChangeKind kind, bool isNew = false, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(debit);

        if (isNew)
        {
            await _store.CreateAsync(debit, cancellationToken);
        }
        else
        {
            await _store.UpdateAsync(debit, cancellationToken);
        }

        foreach (var observer in _services.GetServices<IBankDebitObserver>())
        {
            var work = new BankDebitWork
            {
                ItemId = UniqueId.GenerateId(),
                DebitId = debit.ItemId,
                Kind = kind,
                Actor = AchOriginationActor.Of(_httpContextAccessor).Name,
                Observer = observer.GetType().FullName,
                CreatedUtc = _clock.UtcNow,
            };

            await _queue.EnqueueAsync(work, cancellationToken);
            Schedule(work.ItemId);
        }
    }

    // Told as soon as the request is over and its work saved. Whatever is missed, or was never saved, the background task
    // finds or does not find.
    private void Schedule(string workId)
    {
        if (ShellScope.Current is null)
        {
            return;
        }

        _added.Add(workId);

        if (_added.Count > 1)
        {
            return;
        }

        ShellScope.AddDeferredTask(scope =>
        {
            var ids = _added.ToArray();

            _added.Clear();

            return scope.ServiceProvider.GetRequiredService<LeasedWorkRunner<BankDebitWork>>().RunAsync(ids);
        });
    }
}
