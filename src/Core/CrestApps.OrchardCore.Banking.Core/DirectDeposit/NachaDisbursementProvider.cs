using CrestApps.OrchardCore.Ach;
using CrestApps.OrchardCore.Ach.Services;
using CrestApps.OrchardCore.Banking.AchOrigination;
using CrestApps.OrchardCore.Banking.AchOrigination.Core.Services;
using CrestApps.OrchardCore.Banking.AchOrigination.Models;
using CrestApps.OrchardCore.Banking.AchOrigination.Services;
using CrestApps.OrchardCore.Banking.Disbursements;
using CrestApps.OrchardCore.Banking.Disbursements.Core.Services;
using CrestApps.OrchardCore.Banking.Disbursements.Models;
using CrestApps.OrchardCore.Banking.Disbursements.Services;
using CrestApps.OrchardCore.Banking.Models;
using CrestApps.OrchardCore.Banking.Services;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Banking.DirectDeposit;

/// <summary>
/// Sends a batch as a bank file (Nacha): people's credits as PPD entries and businesses' as CCD entries. ACH Origination
/// makes and records the file with the originator profile of the business's bank account; a person downloads it and sends
/// it to the bank, or a data pipeline or transport delivers it.
/// </summary>
public sealed class NachaDisbursementProvider : IDisbursementProvider
{
    private const string Currency = "USD";

    private readonly IBankAccountManager _bankAccounts;
    private readonly IDisbursementBatchManager _batches;
    private readonly IAchOriginatorProfileService _profiles;
    private readonly IAchFileService _files;
    private readonly IAchReturnItemStore _returns;
    private readonly IBankingCalendar _calendar;
    private readonly ILocalClock _localClock;
    private readonly IClock _clock;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="NachaDisbursementProvider"/> class.
    /// </summary>
    /// <param name="bankAccounts">The bank accounts.</param>
    /// <param name="batches">The batches, for the letter that tells the files of a day apart.</param>
    /// <param name="profiles">The originator profiles.</param>
    /// <param name="files">Makes and records the bank files.</param>
    /// <param name="returns">The returns the bank sent, which hold back the payments a person has to look at.</param>
    /// <param name="calendar">The days banks are open.</param>
    /// <param name="localClock">The site's local time, which the file is stamped with.</param>
    /// <param name="clock">The clock.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public NachaDisbursementProvider(
        IBankAccountManager bankAccounts,
        IDisbursementBatchManager batches,
        IAchOriginatorProfileService profiles,
        IAchFileService files,
        IAchReturnItemStore returns,
        IBankingCalendar calendar,
        ILocalClock localClock,
        IClock clock,
        IStringLocalizer<NachaDisbursementProvider> stringLocalizer)
    {
        _bankAccounts = bankAccounts;
        _batches = batches;
        _profiles = profiles;
        _files = files;
        _returns = returns;
        _calendar = calendar;
        _localClock = localClock;
        _clock = clock;
        S = stringLocalizer;
    }

    /// <inheritdoc />
    public string Name => DisbursementsConstants.Providers.Nacha;

    /// <inheritdoc />
    public LocalizedString DisplayName => S["Bank file (ACH)"];

    /// <inheritdoc />
    public string Method => DisbursementsConstants.Methods.Ach;

    /// <inheritdoc />
    public Permission DownloadPermission => AchOriginationPermissions.DownloadAchFiles;

    /// <inheritdoc />
    public Task<bool> CanSendFromAsync(BankAccount account, CancellationToken cancellationToken = default)
        => Task.FromResult(string.Equals(account?.Currency, Currency, StringComparison.OrdinalIgnoreCase));

    /// <inheritdoc />
    public Task<DateOnly> GetNextArrivalDateAsync(string bankAccountId, DateOnly day, CancellationToken cancellationToken = default)
        => Task.FromResult(_calendar.NextBusinessDay(day));

    /// <inheritdoc />
    public async Task<IReadOnlyList<string>> CheckBatchAsync(DisbursementBatch batch, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(batch);

        if (!string.Equals(batch.Currency, Currency, StringComparison.OrdinalIgnoreCase))
        {
            return [S["A bank file (ACH) pays United States dollars only."]];
        }

        // Without an originator the release says what to set up; the day can be checked only with one.
        return await FindSourceAsync(batch, cancellationToken) is { } source
            && await _profiles.FindForAccountAsync(source, cancellationToken) is { } profile
            && await _files.CheckArrivalDateAsync(profile, batch.EffectiveDate, cancellationToken) is { } problem
                ? [problem]
                : [];
    }

    /// <inheritdoc />
    public async Task<DisbursementSettleCheck> CheckSettleAsync(DisbursementBatch batch, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(batch);

        // A batch made before bank files were recorded has none until a pipeline or a person takes its file. It counts from
        // the day a pipeline delivered it, if one did.
        return await _files.FindByGroupAsync(DisbursementsConstants.AchOwnerKind, batch.ItemId, cancellationToken) switch
        {
            null => new DisbursementSettleCheck(SentUtc: batch.DeliveredUtc),
            { Status: AchFileStatus.Created or AchFileStatus.Transmitting } => new DisbursementSettleCheck(S["The bank file of the batch is not recorded as sent. Mark the file sent first."]),
            { } sent => new DisbursementSettleCheck(SentUtc: sent.TransmittedUtc, LockKey: AchFileLockKeys.File(sent.ItemId)),
        };
    }

    /// <inheritdoc />
    public async Task<IReadOnlyCollection<string>> ListHeldAsync(DisbursementBatch batch, IReadOnlyList<Disbursement> disbursements, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(disbursements);

        // The money may have come back, whichever payment with the trace number the bank means.
        var returns = (await _returns.ListByTraceNumbersAsync([.. disbursements.Select(disbursement => disbursement.TraceNumber)], cancellationToken))
            .ToLookup(item => item.TraceNumber, StringComparer.Ordinal);

        return
        [
            .. disbursements
                .Where(disbursement => !string.IsNullOrEmpty(disbursement.TraceNumber) && returns[disbursement.TraceNumber].Any(item => AchReturnHolds.Holds(item, disbursement.ItemId, isDebit: false, DisbursementAchEntryHandler.MadeUtc(disbursement))))
                .Select(disbursement => disbursement.ItemId),
        ];
    }

    /// <inheritdoc />
    public async Task<DisbursementSubmitResult> SubmitAsync(DisbursementBatch batch, IReadOnlyList<Disbursement> disbursements, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(batch);
        ArgumentNullException.ThrowIfNull(disbursements);

        if (await FindSourceAsync(batch, cancellationToken) is not { } source)
        {
            return DisbursementSubmitResult.Failed(S["The bank account the money leaves from no longer exists."]);
        }

        if (!BankAccountKinds.IsDeposit(source.Kind))
        {
            return DisbursementSubmitResult.Failed(S["A bank file sends money only from a checking or savings account, and {0} is not one.", source.Name]);
        }

        if (await _profiles.FindForAccountAsync(source, cancellationToken) is not { } profile)
        {
            return DisbursementSubmitResult.Failed(S["Set up bank files for {0} first: add an ACH originator that sends from it under Banking.", source.Name]);
        }

        if (!string.Equals(batch.Currency, Currency, StringComparison.OrdinalIgnoreCase))
        {
            return DisbursementSubmitResult.Failed(S["A bank file (ACH) pays United States dollars only."]);
        }

        var localNow = (await _localClock.GetLocalNowAsync()).DateTime;

        if (batch.EffectiveDate < DateOnly.FromDateTime(localNow))
        {
            return DisbursementSubmitResult.Failed(S["The arrival date of the batch is in the past. Cancel the batch and batch its disbursements again with a later date."]);
        }

        // The batch being released is not counted, so this is how many went out before it, in the site's day.
        var dayStartUtc = await _localClock.ConvertToUtcAsync(localNow.Date);
        var request = new AchFileCreateRequest
        {
            Profile = profile,
            OwnerKind = DisbursementsConstants.AchOwnerKind,
            GroupId = batch.ItemId,
            SourceKind = batch.SourceKind,
            AccessScope = batch.AccessScope,
            RevealReason = S["Written to the bank file of batch {0}", batch.ItemId],
            KnownFilesToday = await _batches.CountReleasedAsync(source.ItemId, dayStartUtc, _clock.UtcNow, cancellationToken),
        };

        // People's credits go in a PPD batch, then businesses' in a CCD batch.
        foreach (var group in disbursements.GroupBy(disbursement => disbursement.IsBusinessPayee).OrderBy(group => group.Key))
        {
            request.Batches.Add(new AchFileCreateBatch
            {
                SecCode = group.Key ? AchSecCodes.Ccd : AchSecCodes.Ppd,
                EntryDescription = AccountCheckAmounts.AreHidden(batch.SourceKind) ? DisbursementsConstants.AccountCheckEntryDescription : batch.EntryDescription,
                EffectiveDate = batch.EffectiveDate,
                Entries = group.Select(disbursement => new AchFileCreateEntry
                {
                    OwnerId = disbursement.ItemId,
                    BankAccountId = disbursement.DestinationBankAccountId,
                    IsPrenote = disbursement.IsPrenote,
                    Amount = disbursement.Amount,
                    Name = disbursement.PayeeName,
                    IndividualId = disbursement.Payee.IsEmpty ? disbursement.ItemId : disbursement.Payee.Id,
                }).ToList(),
            });
        }

        var file = await _files.CreateAsync(request, cancellationToken);

        if (!file.Succeeded)
        {
            return DisbursementSubmitResult.Failed([.. file.Errors]);
        }

        var result = new DisbursementSubmitResult
        {
            Succeeded = true,
            File = file.Content,
            FileName = file.File.FileName,
        };

        foreach (var (key, trace) in file.TraceNumbers)
        {
            result.TraceNumbers[key] = trace;
            result.Statuses[key] = DisbursementStatus.Submitted;
        }

        return result;
    }

    private async Task<BankAccount> FindSourceAsync(DisbursementBatch batch, CancellationToken cancellationToken)
        => string.IsNullOrEmpty(batch.SourceBankAccountId) ? null : await _bankAccounts.FindByIdAsync(batch.SourceBankAccountId, cancellationToken);
}
