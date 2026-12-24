using CrestApps.OrchardCore.Banking.AchOrigination.Models;
using CrestApps.OrchardCore.Banking.AchOrigination.Services;
using CrestApps.OrchardCore.Banking.Disbursements;
using CrestApps.OrchardCore.Banking.Disbursements.Models;
using CrestApps.OrchardCore.Banking.Disbursements.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.Banking.DirectDeposit;

/// <summary>
/// Closes the disbursement of an entry the bank returned, and those of a file that was rejected or never sent.
/// </summary>
public sealed class DisbursementAchEntryHandler : IAchEntryHandler
{
    // The disbursement service sends through the providers, one of which makes ACH files, so the services are asked for
    // when they are needed rather than in the constructor.
    private readonly IServiceProvider _serviceProvider;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="DisbursementAchEntryHandler"/> class.
    /// </summary>
    /// <param name="serviceProvider">The services.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public DisbursementAchEntryHandler(IServiceProvider serviceProvider, IStringLocalizer<DisbursementAchEntryHandler> stringLocalizer)
    {
        _serviceProvider = serviceProvider;
        S = stringLocalizer;
    }

    /// <inheritdoc />
    public string OwnerKind => DisbursementsConstants.AchOwnerKind;

    /// <inheritdoc />
    public async Task<AchOriginatedEntry> FindUnregisteredAsync(string traceNumber, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrEmpty(traceNumber) || await Manager.FindByTraceNumberAsync(traceNumber, cancellationToken) is not { Provider: DisbursementsConstants.Providers.Nacha } disbursement)
        {
            return null;
        }

        return Describe(disbursement);
    }

    /// <summary>
    /// Describes a disbursement sent before bank files were recorded as an entry of its file.
    /// </summary>
    /// <param name="disbursement">The disbursement.</param>
    /// <returns>The entry, without its file.</returns>
    internal static AchOriginatedEntry Describe(Disbursement disbursement)
        => new()
        {
            OwnerKind = DisbursementsConstants.AchOwnerKind,
            OwnerId = disbursement.ItemId,
            SourceKind = disbursement.SourceKind,
            AccessScope = disbursement.AccessScope,
            TraceNumber = disbursement.TraceNumber,
            IsPrenote = disbursement.IsPrenote,
            Amount = disbursement.Amount,
            Name = disbursement.PayeeName,
            BankAccountId = disbursement.DestinationBankAccountId,
            EffectiveDate = disbursement.EffectiveDate,
            CreatedUtc = MadeUtc(disbursement),
            ReturnCode = disbursement.Status == DisbursementStatus.Returned ? disbursement.FailureCode : null,
        };

    /// <summary>
    /// Returns when the file of a disbursement was made, however late the file got its record. An imported disbursement
    /// that doesn't say when it was submitted was made no later than the day its money arrived.
    /// </summary>
    /// <param name="disbursement">The disbursement.</param>
    /// <returns>The time, in UTC.</returns>
    internal static DateTime MadeUtc(Disbursement disbursement)
    {
        if (disbursement.SubmittedUtc is { } submitted)
        {
            return submitted;
        }

        return disbursement.EffectiveDate?.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc) is { } arrived && arrived < disbursement.CreatedUtc
            ? arrived
            : disbursement.CreatedUtc;
    }

    /// <inheritdoc />
    public async Task<string> ReturnAsync(AchOriginatedEntry entry, AchReturnItem item, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(entry);
        ArgumentNullException.ThrowIfNull(item);

        if (await Manager.FindByIdAsync(entry.OwnerId, cancellationToken) is not { } disbursement)
        {
            return S["The disbursement no longer exists."];
        }

        return disbursement.Status == DisbursementStatus.Returned || await Service.MarkClosedAsync(disbursement, DisbursementStatus.Returned, item.Code, null, cancellationToken)
            ? null
            : S["The disbursement is {0} and can't be returned.", disbursement.Status.ToString()];
    }

    /// <inheritdoc />
    public async Task RejectAsync(AchOriginatedFile file, IReadOnlyList<AchOriginatedEntry> entries, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(file);

        if (!string.IsNullOrEmpty(file.GroupId) && await _serviceProvider.GetRequiredService<IDisbursementBatchManager>().FindByIdAsync(file.GroupId, cancellationToken) is { } batch)
        {
            await Service.RejectBatchAsync(batch, file.RejectionReason, cancellationToken);
        }
    }

    /// <inheritdoc />
    public async Task ImportedAsync(AchReturnImportResult result, string actor, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(result);

        var applied = result.Items.Where(item => item.OwnerKind == OwnerKind && item.Status == AchReturnItemStatus.Applied).ToList();
        var imported = new DisbursementImportResult
        {
            Returned = applied.Count(item => item.Kind == AchReturnItemKind.Return),
            Corrected = applied.Count(item => item.Kind == AchReturnItemKind.NoticeOfChange),
            AccountsToCheck = applied.Count(item => item.NeedsAccountCheck),
        };

        imported.Problems.AddRange(result.Problems);
        imported.MoreProblems = result.MoreProblems;

        if (imported.Returned == 0 && imported.Problems.Count == 0)
        {
            return;
        }

        foreach (var observer in _serviceProvider.GetServices<IDisbursementBatchObserver>())
        {
            await observer.OnReturnsAppliedAsync(imported, actor, cancellationToken);
        }
    }

    private IDisbursementManager Manager
        => _serviceProvider.GetRequiredService<IDisbursementManager>();

    private IDisbursementService Service
        => _serviceProvider.GetRequiredService<IDisbursementService>();
}
