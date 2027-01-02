using CrestApps.OrchardCore.Invoicing.Workflows;
using CrestApps.OrchardCore.Reports.DataSources;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.Invoicing.Estimates;

/// <summary>
/// Starts when an estimate is sent.
/// </summary>
public sealed class EstimateSentEvent : InvoiceEventActivity
{
    public EstimateSentEvent(IStringLocalizer<EstimateSentEvent> stringLocalizer)
        : base(stringLocalizer)
    {
    }

    /// <inheritdoc />
    public override string Name => nameof(EstimateSentEvent);

    /// <inheritdoc />
    public override LocalizedString DisplayText => S["Estimate sent"];
}
