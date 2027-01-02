using System.Globalization;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Banking.EftOrigination.Models;
using CrestApps.OrchardCore.Banking.EftOrigination.Services;
using CrestApps.OrchardCore.Banking.Models;
using CrestApps.OrchardCore.Banking.Services;
using CrestApps.OrchardCore.Currencies;
using CrestApps.OrchardCore.Numbering;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Banking.EftOrigination.Core.Services;

/// <summary>
/// The default <see cref="IEftFileService"/>.
/// </summary>
public sealed class EftFileService : IEftFileService
{
    private const string FileNumberSeries = "EftOrigination:File:";

    // One series for the whole site, whatever the originator, so a reference never names two payments.
    private const string ReferenceSeries = "EftOrigination:Reference";

    private readonly INamedCatalog<EftOriginatorProfile> _profiles;
    private readonly IBankAccountManager _bankAccounts;
    private readonly IBankAccountService _bankAccountService;
    private readonly INumberSequence _numbers;
    private readonly ILocalClock _localClock;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="EftFileService"/> class.
    /// </summary>
    /// <param name="formats">The file formats.</param>
    /// <param name="profiles">The originators.</param>
    /// <param name="bankAccounts">The bank accounts.</param>
    /// <param name="bankAccountService">Reads the full account numbers a file holds, and records it.</param>
    /// <param name="numbers">Numbers the files and the references.</param>
    /// <param name="localClock">The site's local time, which files are dated with.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public EftFileService(
        IEnumerable<IEftFileFormat> formats,
        INamedCatalog<EftOriginatorProfile> profiles,
        IBankAccountManager bankAccounts,
        IBankAccountService bankAccountService,
        INumberSequence numbers,
        ILocalClock localClock,
        IStringLocalizer<EftFileService> stringLocalizer)
    {
        Formats = [.. formats];
        _profiles = profiles;
        _bankAccounts = bankAccounts;
        _bankAccountService = bankAccountService;
        _numbers = numbers;
        _localClock = localClock;
        S = stringLocalizer;
    }

    /// <inheritdoc />
    public IReadOnlyList<IEftFileFormat> Formats { get; }

    /// <inheritdoc />
    public IEftFileFormat FindFormat(string name)
        => Formats.FirstOrDefault(format => string.Equals(format.Name, name, StringComparison.Ordinal));

    /// <inheritdoc />
    public IReadOnlyList<IEftFileFormat> ListFormats(BankAccount account)
        => [.. Formats.Where(format => format.Reaches(account))];

    /// <inheritdoc />
    public async Task<EftOriginatorProfile> FindOriginatorAsync(string bankAccountId, CancellationToken cancellationToken = default)
        => string.IsNullOrEmpty(bankAccountId)
            ? null
            : (await _profiles.GetAllAsync(cancellationToken)).FirstOrDefault(profile => profile.IsEnabled && profile.BankAccountId == bankAccountId);

    /// <inheritdoc />
    public async Task<IReadOnlyList<string>> CheckAsync(string bankAccountId, string currency, DateOnly date, CancellationToken cancellationToken = default)
    {
        var today = await GetLocalTodayAsync();

        if (date < today)
        {
            return [S["The arrival date is in the past."]];
        }

        var originator = await FindOriginatorAsync(bankAccountId, cancellationToken);
        var account = await FindAccountAsync(bankAccountId, cancellationToken);

        if (account is not null && ListFormats(account).Count == 0)
        {
            return [S["No EFT file format of this site sends {0} from {1} ({2}).", currency, account.Name, account.Country]];
        }

        if (originator is null || FindFormat(originator.Format) is not { } format)
        {
            return [];
        }

        if (!format.Currencies.Contains(currency, StringComparer.OrdinalIgnoreCase))
        {
            return [WrongCurrency(format, currency)];
        }

        return format.CheckArrivalDate(originator, date, today) is { } problem ? [problem] : [];
    }

    /// <inheritdoc />
    public async Task<DateOnly> GetNextArrivalDateAsync(string bankAccountId, DateOnly day, CancellationToken cancellationToken = default)
    {
        var format = await FindOriginatorAsync(bankAccountId, cancellationToken) is { } originator ? FindFormat(originator.Format) : null;

        format ??= ListFormats(await FindAccountAsync(bankAccountId, cancellationToken)).FirstOrDefault();

        return format?.GetNextArrivalDate(day) ?? day.AddDays(1);
    }

    /// <inheritdoc />
    public async Task<EftFileCreateResult> CreateAsync(EftFileCreateRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (await FindAccountAsync(request.BankAccountId, cancellationToken) is not { } account)
        {
            return EftFileCreateResult.Failed(S["The bank account the money leaves from no longer exists."]);
        }

        if (await FindOriginatorAsync(account.ItemId, cancellationToken) is not { } originator)
        {
            return EftFileCreateResult.Failed(S["Set up bank files for {0} first: add an EFT originator that sends from it under Banking.", account.Name]);
        }

        var errors = CheckOriginator(originator, account);

        if (errors.Count > 0)
        {
            return EftFileCreateResult.Failed(errors);
        }

        var format = FindFormat(originator.Format);
        var today = await GetLocalTodayAsync();

        if (!format.Currencies.Contains(request.Currency, StringComparer.OrdinalIgnoreCase))
        {
            errors.Add(WrongCurrency(format, request.Currency));
        }

        if (request.Entries.Any(entry => entry.Date < today))
        {
            errors.Add(S["The arrival date is in the past. Cancel the batch and batch its payments again with a later date."]);
        }

        if (request.Entries.Where(entry => !entry.IsDebit).Sum(entry => entry.Amount) is var total && originator.MaxFileCredits is { } limit && total > limit)
        {
            errors.Add(S["The file sends {0} {2}, more than the {1} {2} the EFT originator {3} allows in a file.", CurrencyScale.Format(total, request.Currency), CurrencyScale.Format(limit, request.Currency), request.Currency, originator.Name]);
        }

        var payments = await FindPaymentsAsync(request, format, errors, cancellationToken);

        if (errors.Count > 0)
        {
            return EftFileCreateResult.Failed(errors);
        }

        var context = new EftFileContext
        {
            Originator = originator,
            Account = account,
            Currency = request.Currency,
            CreationDate = today,
            Number = 1,
            Payments = payments,
        };

        // Everything that can be refused is, before an account number is read.
        if (format.Validate(context) is { Count: > 0 } refusals)
        {
            return EftFileCreateResult.Failed(refusals);
        }

        await RevealAsync(context, request.RevealReason, cancellationToken);

        // Written with a stand-in number first: banks expect the numbers in order, so a file that can't be written takes none.
        if (format.Write(context) is { Succeeded: false } refused)
        {
            return EftFileCreateResult.Failed(refused.Errors);
        }

        var numbering = format.GetNumbering(originator);

        try
        {
            // The reference first: a gap in its series harms nothing, and one in the file numbers makes the bank refuse a file.
            var reference = await _numbers.NextAsync(ReferenceSeries, cancellationToken: cancellationToken);

            for (var i = 0; i < payments.Count; i++)
            {
                payments[i].Reference = string.Create(CultureInfo.InvariantCulture, $"{reference:0000000000}-{i + 1:000000}");
            }

            context.Number = NumberOf(await _numbers.NextAsync(SeriesOf(format, numbering), new NumberSequenceOptions { FirstNumber = numbering.First }, cancellationToken), numbering);
        }
        catch (TimeoutException)
        {
            return EftFileCreateResult.Failed(S["Another file is being made for this bank. Try again in a moment."]);
        }

        var file = format.Write(context);

        if (!file.Succeeded)
        {
            // It was written a moment ago, so this is a fault of the format: nothing of this unit of work may be saved.
            throw new InvalidOperationException($"The EFT file format '{format.Name}' wrote a file and then refused the same file with its number.");
        }

        var result = new EftFileCreateResult { File = file };

        for (var i = 0; i < payments.Count; i++)
        {
            result.References[request.Entries[i].OwnerId] = payments[i].Reference;
        }

        return result;
    }

    /// <inheritdoc />
    public async Task<EftFileCreateResult> CreateTestAsync(EftOriginatorProfile originator, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(originator);

        if (await FindAccountAsync(originator.BankAccountId, cancellationToken) is not { } account)
        {
            return EftFileCreateResult.Failed(S["The bank account the money leaves from no longer exists."]);
        }

        var errors = CheckOriginator(originator, account);

        if (errors.Count > 0)
        {
            return EftFileCreateResult.Failed(errors);
        }

        var format = FindFormat(originator.Format);
        var today = await GetLocalTodayAsync();
        var context = new EftFileContext
        {
            Originator = originator,
            Account = account,
            Currency = account.Currency,
            CreationDate = today,
            Number = await GetNextNumberAsync(originator, cancellationToken) ?? 1,
            IsTest = true,
            Payments =
            [
                new EftFilePayment
                {
                    Amount = 1m,
                    Date = format.GetNextArrivalDate(today),
                    Name = account.HolderName ?? account.Name,
                    Account = account,
                    Reference = "TEST",
                },
            ],
        };

        if (format.Validate(context) is { Count: > 0 } refusals)
        {
            return EftFileCreateResult.Failed(refusals);
        }

        await RevealAsync(context, S["Written to a test file of the EFT originator {0}", originator.Name], cancellationToken);

        var file = format.Write(context);

        return file.Succeeded ? new EftFileCreateResult { File = file } : EftFileCreateResult.Failed(file.Errors);
    }

    /// <inheritdoc />
    public async Task<int?> GetLastNumberAsync(EftOriginatorProfile originator, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(originator);

        if (FindFormat(originator.Format) is not { } format)
        {
            return null;
        }

        var numbering = format.GetNumbering(originator);

        return await _numbers.GetLastAsync(SeriesOf(format, numbering), cancellationToken) is { } last and > 0 ? NumberOf(last, numbering) : null;
    }

    /// <inheritdoc />
    public async Task<int?> GetNextNumberAsync(EftOriginatorProfile originator, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(originator);

        if (FindFormat(originator.Format) is not { } format)
        {
            return null;
        }

        var numbering = format.GetNumbering(originator);

        return await _numbers.GetLastAsync(SeriesOf(format, numbering), cancellationToken) is { } last ? NumberOf(last + 1, numbering) : numbering.First;
    }

    /// <inheritdoc />
    public async Task<string> SetNextNumberAsync(EftOriginatorProfile originator, int next, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(originator);

        if (FindFormat(originator.Format) is not { } format)
        {
            return UnknownFormat(originator);
        }

        var numbering = format.GetNumbering(originator);

        if (next < 1 || next > numbering.Max)
        {
            return S["The next file number must be from 1 to {0}.", numbering.Max];
        }

        try
        {
            await _numbers.SetNextAsync(SeriesOf(format, numbering), next, cancellationToken);
        }
        catch (TimeoutException)
        {
            return S["Another file is being made for this bank. Try again in a moment."];
        }

        return null;
    }

    private List<string> CheckOriginator(EftOriginatorProfile originator, BankAccount account)
    {
        if (FindFormat(originator.Format) is not { } format)
        {
            return [UnknownFormat(originator)];
        }

        if (!BankAccountKinds.IsDeposit(account.Kind) || !format.Reaches(account))
        {
            return [S["An EFT file is sent only from a checking or savings account in {0} that holds {1}, and {2} is not one.", string.Join(", ", format.Countries), string.Join(", ", format.Currencies), account.Name]];
        }

        return account.Status is BankAccountStatus.Closed or BankAccountStatus.Failed
            ? [S["The bank account the money leaves from is closed or failed."]]
            : [];
    }

    private async Task<List<EftFilePayment>> FindPaymentsAsync(EftFileCreateRequest request, IEftFileFormat format, List<string> errors, CancellationToken cancellationToken)
    {
        var payments = new List<EftFilePayment>(request.Entries.Count);

        foreach (var entry in request.Entries)
        {
            var account = await FindAccountAsync(entry.BankAccountId, cancellationToken);

            if (entry.IsPrenote)
            {
                errors.Add(S["{0}: an EFT file can't hold a test entry without money. Verify the bank account another way.", entry.Name]);
            }
            else if (account is null)
            {
                errors.Add(S["{0}: the bank account no longer exists.", entry.Name]);
            }
            else if (!BankAccountKinds.IsDeposit(account.Kind))
            {
                errors.Add(S["{0}: an EFT file reaches only a checking or savings account.", entry.Name]);
            }
            else if (!account.CanReceivePayments())
            {
                // Checked again: the number can have changed, or the account been closed, since the payment was recorded.
                errors.Add(S["{0}: the bank account is not verified any more. Its number changed or it was closed after the payment was recorded, so verify it before you pay.", entry.Name]);
            }
            else if (!format.Reaches(account))
            {
                errors.Add(S["{0}: the bank account is not in {1} or does not hold {2}.", entry.Name, string.Join(", ", format.Countries), string.Join(", ", format.Currencies)]);
            }
            else
            {
                payments.Add(new EftFilePayment
                {
                    IsDebit = entry.IsDebit,
                    Amount = entry.Amount,
                    Date = entry.Date,
                    Name = entry.Name,
                    Account = account,
                    Purpose = entry.Purpose,
                });
            }
        }

        return payments;
    }

    private async Task RevealAsync(EftFileContext context, string reason, CancellationToken cancellationToken)
    {
        context.AccountNumber = await _bankAccountService.RevealAccountNumberAsync(context.Account, reason, cancellationToken);

        foreach (var payment in context.Payments)
        {
            payment.AccountNumber = ReferenceEquals(payment.Account, context.Account)
                ? context.AccountNumber
                : await _bankAccountService.RevealAccountNumberAsync(payment.Account, reason, cancellationToken);
        }
    }

    private async Task<BankAccount> FindAccountAsync(string id, CancellationToken cancellationToken)
        => string.IsNullOrEmpty(id) ? null : await _bankAccounts.FindByIdAsync(id, cancellationToken);

    private async Task<DateOnly> GetLocalTodayAsync()
        => DateOnly.FromDateTime((await _localClock.GetLocalNowAsync()).DateTime);

    private string WrongCurrency(IEftFileFormat format, string currency)
        => S["The EFT file of this account holds {0}, not {1}.", string.Join(", ", format.Currencies), currency];

    private string UnknownFormat(EftOriginatorProfile originator)
        => S["The file format {0} of the EFT originator {1} is not on this site.", originator.Format, originator.Name];

    private static string SeriesOf(IEftFileFormat format, EftNumbering numbering)
        => FileNumberSeries + format.Name + ":" + numbering.Series;

    private static int NumberOf(long sequence, EftNumbering numbering)
        => (int)((sequence - 1) % numbering.Max) + 1;
}
