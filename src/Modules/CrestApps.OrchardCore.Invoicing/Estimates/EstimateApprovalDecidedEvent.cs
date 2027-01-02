using CrestApps.OrchardCore.Invoicing.Workflows;
using CrestApps.OrchardCore.Reports.DataSources;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.Invoicing.Estimates;

/// <summary>
/// Starts when the approval of an estimate is decided: <c>Workflow.Input.ApprovalStatus</c> is Approved or Rejected.
/// </summary>
public sealed class EstimateApprovalDecidedEvent : InvoiceEventActivity
{
    public EstimateApprovalDecidedEvent(IStringLocalizer<EstimateApprovalDecidedEvent> stringLocalizer)
        : base(stringLocalizer)
    {
    }

    /// <inheritdoc />
    public override string Name => nameof(EstimateApprovalDecidedEvent);

    /// <inheritdoc />
    public override LocalizedString DisplayText => S["Estimate Approval Decided"];
}
