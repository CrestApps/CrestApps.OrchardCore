using CrestApps.OrchardCore.Banking.AchOrigination.Models;
using CrestApps.OrchardCore.Banking.AchOrigination.Services;
using CrestApps.OrchardCore.Banking.Disbursements;
using CrestApps.OrchardCore.Banking.Disbursements.Models;
using CrestApps.OrchardCore.Banking.Disbursements.Services;
using CrestApps.OrchardCore.Banking.Services;

namespace CrestApps.OrchardCore.Banking.DirectDeposit;

/// <summary>
/// Finds the recorded bank file of a batch. A batch released before files were recorded gets its record here, the moment
/// its file is about to leave the site, so it is sent, settled and rejected as any other.
/// </summary>
public sealed class DisbursementBatchFileRegistrar
{
    private readonly IAchFileService _achFiles;
    private readonly IAchOriginatorProfileService _profiles;
    private readonly IDisbursementManager _disbursements;
    private readonly IDisbursementFileStore _files;
    private readonly IBankAccountManager _bankAccounts;

    /// <summary>
    /// Initializes a new instance of the <see cref="DisbursementBatchFileRegistrar"/> class.
    /// </summary>
    /// <param name="achFiles">The register of bank files.</param>
    /// <param name="profiles">The originator profiles.</param>
    /// <param name="disbursements">The disbursements.</param>
    /// <param name="files">The files kept with the batches.</param>
    /// <param name="bankAccounts">The bank accounts.</param>
    public DisbursementBatchFileRegistrar(
        IAchFileService achFiles,
        IAchOriginatorProfileService profiles,
        IDisbursementManager disbursements,
        IDisbursementFileStore files,
        IBankAccountManager bankAccounts)
    {
        _achFiles = achFiles;
        _profiles = profiles;
        _disbursements = disbursements;
        _files = files;
        _bankAccounts = bankAccounts;
    }

    /// <summary>
    /// Returns whether a batch waits for its file to be sent, though no file is recorded for it.
    /// </summary>
    /// <param name="batch">The batch.</param>
    /// <returns><see langword="true"/> for one released and not delivered before files were recorded.</returns>
    public static bool CanRegister(DisbursementBatch batch)
    {
        ArgumentNullException.ThrowIfNull(batch);

        return batch is
        {
            Provider: DisbursementsConstants.Providers.Nacha,
            Status: DisbursementBatchStatus.Released,
            HasFile: true,
            DeliveredUtc: null,
        };
    }

    /// <summary>
    /// Finds the recorded file of a batch, and records the file of one that waits without a record.
    /// </summary>
    /// <param name="batch">The batch.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The file, or why it was not recorded. Without either, the batch has no file to record or its file can't be
    /// read. While <see cref="CanRegister"/> is <see langword="true"/> for the batch, its file must not leave the site
    /// without a record.</returns>
    public async Task<AchFileCreateResult> FindOrRegisterAsync(DisbursementBatch batch, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(batch);

        if (await _achFiles.FindByGroupAsync(DisbursementsConstants.AchOwnerKind, batch.ItemId, cancellationToken) is { } recorded)
        {
            return new AchFileCreateResult { File = recorded, AlreadyExisted = true };
        }

        if (!CanRegister(batch) || await _files.ReadAsync(batch.ItemId, cancellationToken) is not { } content)
        {
            return new AchFileCreateResult();
        }

        var source = string.IsNullOrEmpty(batch.SourceBankAccountId) ? null : await _bankAccounts.FindByIdAsync(batch.SourceBankAccountId, cancellationToken);
        var request = new AchFileRegisterRequest
        {
            OwnerKind = DisbursementsConstants.AchOwnerKind,
            GroupId = batch.ItemId,
            SourceKind = batch.SourceKind,
            AccessScope = batch.AccessScope,
            Profile = source is null ? null : await _profiles.FindForAccountAsync(source, cancellationToken),
            BankAccountId = batch.SourceBankAccountId,
            BankAccountName = batch.SourceBankAccountName,
            FileName = batch.FileName ?? $"batch-{batch.ItemId}.txt",
            Content = content,
            CreatedUtc = batch.ReleasedUtc ?? batch.CreatedUtc,
            CreatedBy = batch.ReleasedBy,
        };

        foreach (var disbursement in await _disbursements.ListAsync(batch.DisbursementIds, cancellationToken))
        {
            if (disbursement.BatchId == batch.ItemId && !string.IsNullOrEmpty(disbursement.TraceNumber))
            {
                request.Entries.Add(DisbursementAchEntryHandler.Describe(disbursement));
            }
        }

        return await _achFiles.RegisterAsync(request, cancellationToken);
    }
}
