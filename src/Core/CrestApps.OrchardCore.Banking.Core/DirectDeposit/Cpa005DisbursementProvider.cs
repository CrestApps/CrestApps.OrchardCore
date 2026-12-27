using System.Globalization;
using System.Text;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Banking.Disbursements;
using CrestApps.OrchardCore.Banking.Disbursements.Models;
using CrestApps.OrchardCore.Banking.Disbursements.Services;
using CrestApps.OrchardCore.Banking.EftOrigination.Core;
using CrestApps.OrchardCore.Banking.EftOrigination.Models;
using CrestApps.OrchardCore.Banking.Models;
using CrestApps.OrchardCore.Banking.Services;
using CrestApps.OrchardCore.Eft;
using CrestApps.OrchardCore.Eft.Models;
using CrestApps.OrchardCore.Eft.Services;
using CrestApps.OrchardCore.Numbering;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Banking.DirectDeposit;

/// <summary>
/// Sends a batch of Canadian dollars as an EFT file (Payments Canada Standard 005). A person downloads the file, uploads it
/// to the bank, and records by hand what the bank refuses or returns.
/// </summary>
public sealed class Cpa005DisbursementProvider : IDisbursementProvider
{
    private readonly IBankAccountManager _bankAccounts;
    private readonly IBankAccountService _bankAccountService;
    private readonly INamedCatalog<EftOriginatorProfile> _profiles;
    private readonly IEftFileWriter _writer;
    private readonly INumberSequence _numbers;
    private readonly ILocalClock _localClock;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="Cpa005DisbursementProvider"/> class.
    /// </summary>
    /// <param name="bankAccounts">The bank accounts.</param>
    /// <param name="bankAccountService">Reveals the full account numbers the file holds, and records it.</param>
    /// <param name="profiles">The EFT originators.</param>
    /// <param name="writer">Writes the file.</param>
    /// <param name="numbers">Numbers the files, since a bank refuses a number it just had.</param>
    /// <param name="localClock">The site's local time, which the file is dated with.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public Cpa005DisbursementProvider(
        IBankAccountManager bankAccounts,
        IBankAccountService bankAccountService,
        INamedCatalog<EftOriginatorProfile> profiles,
        IEftFileWriter writer,
        INumberSequence numbers,
        ILocalClock localClock,
        IStringLocalizer<Cpa005DisbursementProvider> stringLocalizer)
    {
        _bankAccounts = bankAccounts;
        _bankAccountService = bankAccountService;
        _profiles = profiles;
        _writer = writer;
        _numbers = numbers;
        _localClock = localClock;
        S = stringLocalizer;
    }

    /// <inheritdoc />
    public string Name => DisbursementsConstants.Providers.Cpa005;

    /// <inheritdoc />
    public LocalizedString DisplayName => S["Bank file (EFT, Canada)"];

    /// <inheritdoc />
    public string Method => DisbursementsConstants.Methods.Ach;

    /// <inheritdoc />
    public bool RecordsReturnsByHand => true;

    /// <inheritdoc />
    public async Task<IReadOnlyList<string>> CheckBatchAsync(DisbursementBatch batch, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(batch);

        if (!IsCanadianDollars(batch))
        {
            return [S["A bank file (EFT, Canada) pays Canadian dollars only."]];
        }

        return batch.EffectiveDate < await GetLocalTodayAsync()
            ? [S["The arrival date is in the past."]]
            : [];
    }

    /// <inheritdoc />
    public async Task<DisbursementSubmitResult> SubmitAsync(DisbursementBatch batch, IReadOnlyList<Disbursement> disbursements, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(batch);
        ArgumentNullException.ThrowIfNull(disbursements);

        if (string.IsNullOrEmpty(batch.SourceBankAccountId) || await _bankAccounts.FindByIdAsync(batch.SourceBankAccountId, cancellationToken) is not { } source)
        {
            return DisbursementSubmitResult.Failed(S["The bank account the money leaves from no longer exists."]);
        }

        if (!IsCanadianDollars(batch))
        {
            return DisbursementSubmitResult.Failed(S["A bank file (EFT, Canada) pays Canadian dollars only."]);
        }

        if (!BankAccountKinds.IsDeposit(source.Kind) || !EftBankAccounts.IsCanadian(source))
        {
            return DisbursementSubmitResult.Failed(S["A bank file (EFT, Canada) sends money only from a checking or savings account in Canada, and {0} is not one.", source.Name]);
        }

        if ((await _profiles.GetAllAsync(cancellationToken)).FirstOrDefault(entry => entry.IsEnabled && entry.BankAccountId == source.ItemId) is not { } profile)
        {
            return DisbursementSubmitResult.Failed(S["Set up bank files for {0} first: add an EFT originator that sends from it under Banking.", source.Name]);
        }

        var today = await GetLocalTodayAsync();

        if (batch.EffectiveDate < today)
        {
            return DisbursementSubmitResult.Failed(S["The arrival date of the batch is in the past. Cancel the batch and batch its disbursements again with a later date."]);
        }

        if (disbursements.Sum(disbursement => disbursement.Amount) is var total && profile.MaxFileCredits is { } limit && total > limit)
        {
            return DisbursementSubmitResult.Failed(S["The batch sends {0:N2} CAD, more than the {1:N2} CAD the EFT originator {2} allows in a file.", total, limit, profile.Name]);
        }

        // Everything that can be refused is, before an account number is revealed.
        var errors = new List<string>();
        var payees = new List<(Disbursement Disbursement, BankAccount Account)>(disbursements.Count);

        foreach (var disbursement in disbursements)
        {
            var account = string.IsNullOrEmpty(disbursement.DestinationBankAccountId) ? null : await _bankAccounts.FindByIdAsync(disbursement.DestinationBankAccountId, cancellationToken);

            if (disbursement.IsPrenote)
            {
                errors.Add(S["{0}: an EFT file can't hold a test entry without money. Verify the bank account another way.", disbursement.PayeeName]);
            }
            else if (account is null)
            {
                errors.Add(S["{0}: the bank account no longer exists.", disbursement.PayeeName]);
            }
            else if (!EftBankAccounts.IsCanadian(account))
            {
                errors.Add(S["{0}: the bank account is not a Canadian dollar account in Canada.", disbursement.PayeeName]);
            }
            else
            {
                payees.Add((disbursement, account));
            }
        }

        if (errors.Count > 0)
        {
            return DisbursementSubmitResult.Failed([.. errors]);
        }

        var reason = S["Written to the bank file of batch {0}", batch.ItemId];
        var request = new EftFileRequest
        {
            OriginatorId = profile.OriginatorId,
            DestinationDataCentre = profile.DestinationDataCentre,
            FileCreationNumber = 1,
            CreationDate = today,
            Currency = EftBankAccounts.Currency,
            ShortName = profile.ShortName,
            LongName = profile.LongName,
            DirectClearerUserId = profile.DirectClearerUserId,
            ReturnInstitutionNumber = source.RoutingNumber,
            ReturnAccountNumber = await _bankAccountService.RevealAccountNumberAsync(source, reason, cancellationToken),
        };

        foreach (var (disbursement, account) in payees)
        {
            request.Payments.Add(new EftPayment
            {
                Direction = EftDirection.Credit,
                TransactionCode = string.Equals(disbursement.SourceKind, DisbursementsConstants.PayStatementSourceKind, StringComparison.Ordinal) ? EftTransactionCodes.Payroll : profile.TransactionCode,
                Amount = disbursement.Amount,
                FundsDate = batch.EffectiveDate,
                InstitutionNumber = account.RoutingNumber,
                AccountNumber = await _bankAccountService.RevealAccountNumberAsync(account, reason, cancellationToken),
                Name = disbursement.PayeeName,
            });
        }

        // Written with a stand-in number first: banks expect the numbers in order, so a file that can't be written takes none.
        if (_writer.Write(request) is { Succeeded: false } refused)
        {
            return DisbursementSubmitResult.Failed([.. refused.Errors.Select(error => error.Value)]);
        }

        // Accounts that share an originator id share its numbers.
        var sequence = await _numbers.NextAsync(
            $"EftFile:{profile.OriginatorId.ToUpperInvariant()}:{profile.DestinationDataCentre}",
            new NumberSequenceOptions { FirstNumber = profile.FirstFileCreationNumber },
            cancellationToken);

        request.FileCreationNumber = (int)((sequence - 1) % EftFormat.MaxFileCreationNumber) + 1;

        var result = new DisbursementSubmitResult { Succeeded = true };

        // The bank names this reference when it returns a payment: the file, which never repeats here, and the place in it.
        for (var i = 0; i < payees.Count; i++)
        {
            var id = payees[i].Disbursement.ItemId;

            request.Payments[i].CrossReference = string.Create(CultureInfo.InvariantCulture, $"{sequence:0000}-{i + 1:000000}");
            result.TraceNumbers[id] = request.Payments[i].CrossReference;
            result.Statuses[id] = DisbursementStatus.Submitted;
        }

        var file = _writer.Write(request);

        if (!file.Succeeded)
        {
            return DisbursementSubmitResult.Failed([.. file.Errors.Select(error => error.Value)]);
        }

        result.File = Encoding.ASCII.GetBytes(file.Content);
        result.FileName = string.Create(CultureInfo.InvariantCulture, $"eft-{today:yyyyMMdd}-{request.FileCreationNumber:0000}.txt");

        return result;
    }

    private async Task<DateOnly> GetLocalTodayAsync()
        => DateOnly.FromDateTime((await _localClock.GetLocalNowAsync()).DateTime);

    private static bool IsCanadianDollars(DisbursementBatch batch)
        => string.Equals(batch.Currency, EftBankAccounts.Currency, StringComparison.OrdinalIgnoreCase);
}
