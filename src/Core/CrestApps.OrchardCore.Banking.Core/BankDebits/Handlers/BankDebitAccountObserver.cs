using CrestApps.OrchardCore.Banking.BankDebits.Services;
using CrestApps.OrchardCore.Banking.Models;
using CrestApps.OrchardCore.Banking.Services;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Environment.Shell.Scope;

namespace CrestApps.OrchardCore.Banking.BankDebits.Core.Handlers;

/// <summary>
/// Stops the open debits of an account that can't be debited any more. That runs after the change is saved, because it saves
/// the unit of work itself; whatever it misses is stopped before the next bank file leaves the site.
/// </summary>
public sealed class BankDebitAccountObserver : IBankAccountObserver
{
    /// <inheritdoc />
    public Task OnChangedAsync(BankAccountChange change, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(change);

        var ended = change.Has(BankAccountChangeKind.Deleted)
            || change.Has(BankAccountChangeKind.NumberChanged)
            || (change.Has(BankAccountChangeKind.StatusChanged) && change.Account.Status != BankAccountStatus.Verified);

        if (ended && ShellScope.Current is not null)
        {
            var id = change.Account.ItemId;

            ShellScope.AddDeferredTask(scope => scope.ServiceProvider.GetRequiredService<IBankDebitService>().StopAsync(id, null));
        }

        return Task.CompletedTask;
    }
}
