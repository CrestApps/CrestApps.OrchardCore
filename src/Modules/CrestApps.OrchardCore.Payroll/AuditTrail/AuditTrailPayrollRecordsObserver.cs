using CrestApps.OrchardCore.Payroll.Services;
using OrchardCore.AuditTrail.Services;
using OrchardCore.AuditTrail.Services.Models;

namespace CrestApps.OrchardCore.Payroll.AuditTrail;

/// <summary>
/// Records who filed, amended and typed amounts on tax filings, and who changed records of employment, reports of new
/// hires and the agencies' file schemas: never an amount or a tax id.
/// </summary>
internal sealed class AuditTrailPayrollRecordsObserver : IPayrollFilingObserver, IPayrollActivityObserver
{
    private readonly IAuditTrailManager _auditTrailManager;

    public AuditTrailPayrollRecordsObserver(IAuditTrailManager auditTrailManager)
    {
        _auditTrailManager = auditTrailManager;
    }

    public Task ChangedAsync(PayrollFilingChange change, CancellationToken cancellationToken = default)
        => change.Kind == PayrollFilingChangeKind.Prepared
            ? Task.CompletedTask
            : _auditTrailManager.RecordEventAsync(new AuditTrailContext<PayrollAuditData>(
                PayrollAuditTrailEvents.FilingChanged,
                PayrollAuditTrailEvents.CategoryName,
                change.Filing?.ItemId ?? change.EmployerId,
                userId: change.ActorId,
                userName: change.Actor,
                new PayrollAuditData
                {
                    EmployerId = change.EmployerId,
                    Change = change.Kind.ToString(),
                    Detail = change.Filing is { } filing ? $"{filing.Form} {filing.Period}" : change.Year.ToString(System.Globalization.CultureInfo.InvariantCulture),
                    Reason = change.Filing?.Reference,
                }));

    public Task DoneAsync(PayrollActivity activity, CancellationToken cancellationToken = default)
        => _auditTrailManager.RecordEventAsync(new AuditTrailContext<PayrollAuditData>(
            EventFor(activity.Kind),
            PayrollAuditTrailEvents.CategoryName,
            activity.RecordId,
            userId: activity.ActorId,
            userName: activity.Actor,
            new PayrollAuditData
            {
                StaffMemberId = activity.StaffMemberId,
                EmployerId = activity.EmployerId,
                Change = activity.Kind.ToString(),
                Detail = activity.Detail,
                Reason = activity.Reason,
            }));

    internal static string EventFor(PayrollActivityKind kind)
        => kind switch
        {
            PayrollActivityKind.FilingAmountAdded or PayrollActivityKind.FilingAmountReplaced or PayrollActivityKind.FilingAmountRemoved => PayrollAuditTrailEvents.FilingAmountTyped,
            PayrollActivityKind.RecordOfEmploymentAdded or PayrollActivityKind.RecordOfEmploymentIssued or PayrollActivityKind.RecordOfEmploymentRemoved => PayrollAuditTrailEvents.RecordOfEmploymentChanged,
            PayrollActivityKind.RecordOfEmploymentImported or PayrollActivityKind.TaxExceptionsImported => PayrollAuditTrailEvents.RecordsImported,
            PayrollActivityKind.NewHireReported or PayrollActivityKind.NewHireReportRemoved => PayrollAuditTrailEvents.NewHireReportChanged,
            PayrollActivityKind.FileSchemaKept or PayrollActivityKind.FileSchemaRemoved => PayrollAuditTrailEvents.FileSchemaChanged,
            _ => throw new ArgumentOutOfRangeException(nameof(kind)),
        };
}
