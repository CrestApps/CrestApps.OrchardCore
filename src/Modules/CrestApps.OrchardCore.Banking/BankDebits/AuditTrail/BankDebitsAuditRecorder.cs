using CrestApps.OrchardCore.Banking.BankDebits.Models;
using CrestApps.OrchardCore.Banking.BankDebits.Services;
using OrchardCore.AuditTrail.Services;
using OrchardCore.AuditTrail.Services.Models;

namespace CrestApps.OrchardCore.Banking.BankDebits.AuditTrail;

/// <summary>
/// Writes the changes of bank debits to the Audit Trail.
/// </summary>
internal sealed class BankDebitsAuditRecorder : IBankDebitObserver
{
    private readonly IAuditTrailManager _auditTrail;

    /// <summary>
    /// Initializes a new instance of the <see cref="BankDebitsAuditRecorder"/> class.
    /// </summary>
    /// <param name="auditTrail">The Audit Trail.</param>
    public BankDebitsAuditRecorder(IAuditTrailManager auditTrail)
    {
        _auditTrail = auditTrail;
    }

    /// <inheritdoc />
    public Task OnChangedAsync(BankDebitChange change, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(change);

        var debit = change.Debit;

        return _auditTrail.RecordEventAsync(new AuditTrailContext<BankDebitAuditData>(
            BankDebitsAuditTrailEvents.NameOf(change.Kind),
            BankDebitsAuditTrailEvents.CategoryName,
            debit.ItemId,
            userId: null,
            userName: change.Actor,
            new BankDebitAuditData
            {
                DebitId = debit.ItemId,
                PayerName = debit.PayerName,
                Amount = debit.Amount,
                Currency = debit.Currency,
                AccountLastFour = debit.AccountLastFour,
                AuthorizationId = debit.AuthorizationId,
                SourceKind = debit.Source.Kind,
                SourceId = debit.Source.Id,
                Status = debit.Status.ToString(),
                FileId = debit.Current?.FileId,
                TraceNumber = debit.Current?.TraceNumber,
                ReturnCode = debit.ReturnCode,
                Note = change.Kind == BankDebitChangeKind.Reviewed ? debit.ReviewNote : debit.FailureReason,
            }));
    }
}
