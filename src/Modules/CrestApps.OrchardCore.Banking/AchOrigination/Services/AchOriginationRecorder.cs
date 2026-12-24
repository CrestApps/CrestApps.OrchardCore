using CrestApps.OrchardCore.Banking.AchOrigination.AuditTrail;
using CrestApps.OrchardCore.Banking.AchOrigination.Models;
using CrestApps.OrchardCore.Banking.Disbursements.Core.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using OrchardCore.AuditTrail.Services;
using OrchardCore.AuditTrail.Services.Models;

namespace CrestApps.OrchardCore.Banking.AchOrigination.Services;

/// <summary>
/// Records what happens to ACH files, returns and notices of change, and who did it: in the log, and in the Audit Trail
/// when it is on. It never writes an account number.
/// </summary>
internal sealed class AchOriginationRecorder : IAchOriginationObserver
{
    private readonly IServiceProvider _serviceProvider;
    private readonly ILogger _logger;

    public AchOriginationRecorder(IServiceProvider serviceProvider, ILogger<AchOriginationRecorder> logger)
    {
        _serviceProvider = serviceProvider;
        _logger = logger;
    }

    public Task OnFileChangedAsync(AchFileChange change, CancellationToken cancellationToken = default)
    {
        var file = change.File;

        if (_logger.IsEnabled(LogLevel.Information))
        {
            _logger.LogInformation("ACH file '{FileId}': {Change}. {EntryCount} entries.", file.ItemId, change.Kind, file.EntryCount);
        }

        var name = change.Kind switch
        {
            AchFileChangeKind.Created => AchOriginationAuditTrailEvents.FileCreated,
            AchFileChangeKind.Downloaded => AchOriginationAuditTrailEvents.FileDownloaded,
            AchFileChangeKind.Transmitted => AchOriginationAuditTrailEvents.FileTransmitted,
            AchFileChangeKind.Acknowledged => AchOriginationAuditTrailEvents.FileAcknowledged,
            AchFileChangeKind.NotUploaded => AchOriginationAuditTrailEvents.FileNotUploaded,
            AchFileChangeKind.Reopened => AchOriginationAuditTrailEvents.FileReopened,
            _ => AchOriginationAuditTrailEvents.FileRejected,
        };

        return RecordAsync(name, file.ItemId, change.ActorId, change.Actor, new AchOriginationAuditData
        {
            FileId = file.ItemId,
            FileName = file.FileName,
            Originator = file.ProfileName,
            EntryCount = file.EntryCount,
            Credits = AccountCheckAmounts.Visible(file.SourceKind, file.TotalCredits),
            Debits = AccountCheckAmounts.Visible(file.SourceKind, file.TotalDebits),
            ContentHash = file.ContentHash,
            Status = file.Status.ToString(),
            Note = file.RejectionReason,
        });
    }

    public Task OnReturnItemChangedAsync(AchReturnItemChange change, CancellationToken cancellationToken = default)
    {
        var item = change.Item;

        if (_logger.IsEnabled(LogLevel.Information))
        {
            _logger.LogInformation("ACH {Kind} '{ItemId}' with the code {Code} is {Status}.", item.Kind, item.ItemId, item.Code, item.Status);
        }

        return RecordAsync(
            change.IsNew ? AchOriginationAuditTrailEvents.ReturnReceived : AchOriginationAuditTrailEvents.ReturnSettled,
            item.ItemId,
            change.ActorId,
            change.Actor,
            new AchOriginationAuditData
            {
                FileId = item.FileId,
                FileName = item.ImportFileName,
                Credits = item.IsDebit ? null : AccountCheckAmounts.Visible(item.SourceKind, item.Amount),
                Debits = item.IsDebit ? item.Amount : null,
                TraceNumber = item.TraceNumber,
                Code = item.Code,
                Kind = item.Kind.ToString(),
                Status = item.Status.ToString(),
                NotReturned = item.NotReturned.Count > 0 ? [.. item.NotReturned] : null,
                Note = item.Note,
            });
    }

    private async Task RecordAsync(string name, string correlationId, string userId, string userName, AchOriginationAuditData data)
    {
        if (_serviceProvider.GetService<IAuditTrailManager>() is not { } auditTrail)
        {
            return;
        }

        await auditTrail.RecordEventAsync(new AuditTrailContext<AchOriginationAuditData>(
            name,
            AchOriginationAuditTrailEvents.CategoryName,
            correlationId,
            userId: userId,
            userName: userName,
            data));
    }
}
