using CrestApps.OrchardCore.Banking.EftOrigination.Models;
using CrestApps.OrchardCore.Banking.Models;

namespace CrestApps.OrchardCore.Banking.EftOrigination.Services;

/// <summary>
/// Makes EFT files for whoever sends or collects money: it finds the originator, checks the file, numbers it and has the
/// originator's format write it. It does not send the file.
/// </summary>
public interface IEftFileService
{
    /// <summary>
    /// Gets the formats of the site.
    /// </summary>
    IReadOnlyList<IEftFileFormat> Formats { get; }

    /// <summary>
    /// Finds a format by name.
    /// </summary>
    /// <param name="name">The name.</param>
    /// <returns>The format, or <see langword="null"/>.</returns>
    IEftFileFormat FindFormat(string name);

    /// <summary>
    /// Lists the formats that reach a bank account, by its country and currency.
    /// </summary>
    /// <param name="account">The account.</param>
    /// <returns>The formats.</returns>
    IReadOnlyList<IEftFileFormat> ListFormats(BankAccount account);

    /// <summary>
    /// Finds the originator that sends files from an account.
    /// </summary>
    /// <param name="bankAccountId">The business's account.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The originator, or <see langword="null"/> when none is on.</returns>
    Task<EftOriginatorProfile> FindOriginatorAsync(string bankAccountId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Checks, before payments are put together, whether a file could send them.
    /// </summary>
    /// <param name="bankAccountId">The business's account.</param>
    /// <param name="currency">The currency.</param>
    /// <param name="date">The day the money should arrive.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>What is wrong. An account without an originator is not: one can be added before the file is made.</returns>
    Task<IReadOnlyList<string>> CheckAsync(string bankAccountId, string currency, DateOnly date, CancellationToken cancellationToken = default);

    /// <summary>
    /// Gets the first day after a day money sent from an account can arrive.
    /// </summary>
    /// <param name="bankAccountId">The business's account.</param>
    /// <param name="day">The day.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The day.</returns>
    Task<DateOnly> GetNextArrivalDateAsync(string bankAccountId, DateOnly day, CancellationToken cancellationToken = default);

    /// <summary>
    /// Makes a file. A refused one takes no number and, unless the numbers themselves don't fit, reads no account number.
    /// </summary>
    /// <param name="request">The payments.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The file, or what is wrong.</returns>
    Task<EftFileCreateResult> CreateAsync(EftFileCreateRequest request, CancellationToken cancellationToken = default);

    /// <summary>
    /// Makes a file that tests the bank's side: one payment of 1.00 from the business's account to itself. It takes no file
    /// number.
    /// </summary>
    /// <param name="originator">The originator.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The file, or what is wrong.</returns>
    Task<EftFileCreateResult> CreateTestAsync(EftOriginatorProfile originator, CancellationToken cancellationToken = default);

    /// <summary>
    /// Gets the number of the last file of an originator.
    /// </summary>
    /// <param name="originator">The originator.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The number, or <see langword="null"/> before the first file.</returns>
    Task<int?> GetLastNumberAsync(EftOriginatorProfile originator, CancellationToken cancellationToken = default);

    /// <summary>
    /// Gets the number the next file of an originator gets.
    /// </summary>
    /// <param name="originator">The originator.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The number, or <see langword="null"/> when the originator's format is not on this site.</returns>
    Task<int?> GetNextNumberAsync(EftOriginatorProfile originator, CancellationToken cancellationToken = default);

    /// <summary>
    /// Sets the number of the next file, such as when the bank expects another one after a refused file.
    /// </summary>
    /// <param name="originator">The originator.</param>
    /// <param name="next">The number.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>Why it can't be set, or <see langword="null"/>.</returns>
    Task<string> SetNextNumberAsync(EftOriginatorProfile originator, int next, CancellationToken cancellationToken = default);
}
