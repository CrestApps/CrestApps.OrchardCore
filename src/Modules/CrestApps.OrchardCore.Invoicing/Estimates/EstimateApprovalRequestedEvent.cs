using CrestApps.OrchardCore.Invoicing.Workflows;
using CrestApps.OrchardCore.Reports.DataSources;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.Invoicing.Estimates;

/// <summary>
/// Starts when an estimate is submitted for approval of its margin or discount.
/// </summary>
public sealed class EstimateApprovalRequestedEvent : InvoiceEventActivity
{
    public EstimateApprovalRequestedEvent(IStringLocalizer<EstimateApprovalRequestedEvent> stringLocalizer)
        : base(stringLocalizer)
    {
    }

    /// <inheritdoc />
    public override string Name => nameof(EstimateApprovalRequestedEvent);

    /// <inheritdoc />
    public override LocalizedString DisplayText => S["Estimate Approval Requested"];
}
