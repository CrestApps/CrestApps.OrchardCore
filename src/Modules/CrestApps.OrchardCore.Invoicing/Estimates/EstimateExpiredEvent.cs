using CrestApps.OrchardCore.Invoicing.Workflows;
using CrestApps.OrchardCore.Reports.DataSources;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.Invoicing.Estimates;

/// <summary>
/// Starts when an estimate expires unanswered.
/// </summary>
public sealed class EstimateExpiredEvent : InvoiceEventActivity
{
    public EstimateExpiredEvent(IStringLocalizer<EstimateExpiredEvent> stringLocalizer)
        : base(stringLocalizer)
    {
    }

    /// <inheritdoc />
    public override string Name => nameof(EstimateExpiredEvent);

    /// <inheritdoc />
    public override LocalizedString DisplayText => S["Estimate expired"];
}
