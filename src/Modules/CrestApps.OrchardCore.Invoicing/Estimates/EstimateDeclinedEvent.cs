using CrestApps.OrchardCore.Invoicing.Workflows;
using CrestApps.OrchardCore.Reports.DataSources;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.Invoicing.Estimates;

/// <summary>
/// Starts when the customer declines an estimate.
/// </summary>
public sealed class EstimateDeclinedEvent : InvoiceEventActivity
{
    public EstimateDeclinedEvent(IStringLocalizer<EstimateDeclinedEvent> stringLocalizer)
        : base(stringLocalizer)
    {
    }

    /// <inheritdoc />
    public override string Name => nameof(EstimateDeclinedEvent);

    /// <inheritdoc />
    public override LocalizedString DisplayText => S["Estimate declined"];
}
