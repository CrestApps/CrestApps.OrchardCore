using System.Security.Claims;
using CrestApps.OrchardCore.Attachments.Services;
using CrestApps.OrchardCore.Expenses.Core.Services;
using CrestApps.OrchardCore.Expenses.Services;
using CrestApps.OrchardCore.Records;

namespace CrestApps.OrchardCore.Expenses.Services;

/// <summary>
/// Who may open and change the receipts of an expense report (R12): those who may see the report open them; only its
/// own person, while it is a draft or rejected, adds or removes them. Everyone else is refused, whatever the link.
/// </summary>
internal sealed class ExpenseReceiptAccess : IAttachmentAccessProvider
{
    private readonly ExpenseReportStore _reports;
    private readonly IExpenseAccessService _access;

    public ExpenseReceiptAccess(ExpenseReportStore reports, IExpenseAccessService access)
    {
        _reports = reports;
        _access = access;
    }

    public string OwnerKind => ExpensesConstants.RecordKinds.ExpenseReport;

    public async Task<bool> CanViewAsync(ClaimsPrincipal user, RecordRef owner, CancellationToken cancellationToken = default)
        => await _reports.FindByIdAsync(owner.Id, cancellationToken) is { } report
            && await _access.CanViewAsync(user, report, cancellationToken);

    public async Task<bool> CanManageAsync(ClaimsPrincipal user, RecordRef owner, CancellationToken cancellationToken = default)
        => await _reports.FindByIdAsync(owner.Id, cancellationToken) is { } report
            && await _access.CanEditAsync(user, report, cancellationToken);
}
