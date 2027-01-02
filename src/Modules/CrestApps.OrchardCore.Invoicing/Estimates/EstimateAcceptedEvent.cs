using CrestApps.OrchardCore.Invoicing.Workflows;
using CrestApps.OrchardCore.Reports.DataSources;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.Invoicing.Estimates;

/// <summary>
/// Starts when the customer accepts an estimate.
/// </summary>
public sealed class EstimateAcceptedEvent : InvoiceEventActivity
{
    public EstimateAcceptedEvent(IStringLocalizer<EstimateAcceptedEvent> stringLocalizer)
        : base(stringLocalizer)
    {
    }

    /// <inheritdoc />
    public override string Name => nameof(EstimateAcceptedEvent);

    /// <inheritdoc />
    public override LocalizedString DisplayText => S["Estimate accepted"];
}
