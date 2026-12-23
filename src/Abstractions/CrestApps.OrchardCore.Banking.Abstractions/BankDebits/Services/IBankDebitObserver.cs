using CrestApps.OrchardCore.Banking.BankDebits.Models;

namespace CrestApps.OrchardCore.Banking.BankDebits.Services;

/// <summary>
/// Told of each change of a debit after it was saved, in a scope of its own. One that fails is told again later, so it must
/// bear being told twice, and in another order than things happened.
/// </summary>
public interface IBankDebitObserver
{
    /// <summary>
    /// Handles a change.
    /// </summary>
    /// <param name="change">The change.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    Task OnChangedAsync(BankDebitChange change, CancellationToken cancellationToken = default);
}
