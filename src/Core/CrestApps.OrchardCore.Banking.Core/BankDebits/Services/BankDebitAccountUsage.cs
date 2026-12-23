using CrestApps.OrchardCore.Banking.Models;
using CrestApps.OrchardCore.Banking.Services;
using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.Banking.BankDebits.Core.Services;

/// <summary>
/// Keeps an account money was collected from: a return can name it for years.
/// </summary>
public sealed class BankDebitAccountUsage : IBankAccountUsage
{
    private readonly IBankDebitStore _store;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="BankDebitAccountUsage"/> class.
    /// </summary>
    /// <param name="store">The debits.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public BankDebitAccountUsage(IBankDebitStore store, IStringLocalizer<BankDebitAccountUsage> stringLocalizer)
    {
        _store = store;
        S = stringLocalizer;
    }

    /// <inheritdoc />
    public async Task<string> GetUsageAsync(BankAccount account, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(account);

        return await _store.UsesBankAccountAsync(account.ItemId, cancellationToken) ? S["Bank debits were made from it."] : null;
    }
}
