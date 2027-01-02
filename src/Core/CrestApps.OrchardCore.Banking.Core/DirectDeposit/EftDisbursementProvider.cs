using CrestApps.OrchardCore.Banking.Disbursements;
using CrestApps.OrchardCore.Banking.Disbursements.Models;
using CrestApps.OrchardCore.Banking.Disbursements.Services;
using CrestApps.OrchardCore.Banking.EftOrigination;
using CrestApps.OrchardCore.Banking.EftOrigination.Models;
using CrestApps.OrchardCore.Banking.EftOrigination.Services;
using CrestApps.OrchardCore.Banking.Models;
using Microsoft.Extensions.Localization;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Banking.DirectDeposit;

/// <summary>
/// Sends a batch as an EFT file, in the format of the originator of the business's account. A person downloads the file,
/// uploads it to the bank, and records that it was sent and what the bank refuses or returns.
/// </summary>
public sealed class EftDisbursementProvider : IDisbursementProvider
{
    private readonly IEftFileService _files;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="EftDisbursementProvider"/> class.
    /// </summary>
    /// <param name="files">Makes the files.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public EftDisbursementProvider(IEftFileService files, IStringLocalizer<EftDisbursementProvider> stringLocalizer)
    {
        _files = files;
        S = stringLocalizer;
    }

    /// <inheritdoc />
    public string Name => DisbursementsConstants.Providers.Eft;

    /// <inheritdoc />
    public LocalizedString DisplayName => S["Bank file (EFT)"];

    /// <inheritdoc />
    public string Method => DisbursementsConstants.Methods.Eft;

    /// <inheritdoc />
    public bool SendsToBankAccounts => true;

    /// <inheritdoc />
    public bool IsSentByHand => true;

    /// <inheritdoc />
    public bool RecordsReturnsByHand => true;

    /// <inheritdoc />
    public Permission DownloadPermission => EftOriginationPermissions.DownloadEftFiles;

    /// <inheritdoc />
    public Task<bool> CanSendFromAsync(BankAccount account, CancellationToken cancellationToken = default)
        => Task.FromResult(_files.ListFormats(account).Count > 0);

    /// <inheritdoc />
    public Task<DateOnly> GetNextArrivalDateAsync(string bankAccountId, DateOnly day, CancellationToken cancellationToken = default)
        => _files.GetNextArrivalDateAsync(bankAccountId, day, cancellationToken);

    /// <inheritdoc />
    public Task<IReadOnlyList<string>> CheckBatchAsync(DisbursementBatch batch, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(batch);

        return _files.CheckAsync(batch.SourceBankAccountId, batch.Currency, batch.EffectiveDate, cancellationToken);
    }

    /// <inheritdoc />
    public Task<DisbursementSettleCheck> CheckSettleAsync(DisbursementBatch batch, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(batch);

        return Task.FromResult(batch.DeliveredUtc is { } sent
            ? new DisbursementSettleCheck(SentUtc: sent)
            : new DisbursementSettleCheck(S["The bank file of the batch is not recorded as sent. Mark the file sent first."]));
    }

    /// <inheritdoc />
    public async Task<DisbursementSubmitResult> SubmitAsync(DisbursementBatch batch, IReadOnlyList<Disbursement> disbursements, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(batch);
        ArgumentNullException.ThrowIfNull(disbursements);

        var file = await _files.CreateAsync(new EftFileCreateRequest
        {
            BankAccountId = batch.SourceBankAccountId,
            Currency = batch.Currency,
            RevealReason = S["Written to the bank file of batch {0}", batch.ItemId],
            Entries = [.. disbursements.Select(disbursement => new EftFileCreateEntry
            {
                OwnerId = disbursement.ItemId,
                IsPrenote = disbursement.IsPrenote,
                BankAccountId = disbursement.DestinationBankAccountId,
                Name = disbursement.PayeeName,
                Amount = disbursement.Amount,
                Date = batch.EffectiveDate,
                Purpose = disbursement.Purpose,
            })],
        }, cancellationToken);

        if (!file.Succeeded)
        {
            return DisbursementSubmitResult.Failed([.. file.Errors]);
        }

        var result = new DisbursementSubmitResult
        {
            Succeeded = true,
            File = file.File.Content,
            FileName = file.File.FileName,
        };

        foreach (var (id, reference) in file.References)
        {
            result.TraceNumbers[id] = reference;
            result.Statuses[id] = DisbursementStatus.Submitted;
        }

        return result;
    }
}
