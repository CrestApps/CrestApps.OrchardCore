using CrestApps.OrchardCore.Banking.BankDebits.Models;
using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.Banking.BankDebits.Services;

/// <summary>
/// Takes debits to the banks. The built-in one makes ACH files.
/// </summary>
public interface IBankDebitProvider
{
    /// <summary>
    /// Gets the name debits keep.
    /// </summary>
    string Name { get; }

    /// <summary>
    /// Gets the name people see.
    /// </summary>
    LocalizedString DisplayName { get; }

    /// <summary>
    /// Takes the debits, all or none, inside the caller's unit of work: nothing may leave the site before the caller saved.
    /// </summary>
    /// <param name="submission">The debits.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    Task<BankDebitSubmitResult> SubmitAsync(BankDebitSubmission submission, CancellationToken cancellationToken = default);

    /// <summary>
    /// Lists the debits that must not clear yet, because the bank sent something back that can be about them.
    /// </summary>
    /// <param name="debits">The debits.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Their identifiers.</returns>
    Task<IReadOnlyCollection<string>> ListHeldAsync(IReadOnlyList<BankDebit> debits, CancellationToken cancellationToken = default);
}
