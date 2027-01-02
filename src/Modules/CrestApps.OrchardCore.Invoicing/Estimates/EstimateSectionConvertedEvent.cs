using CrestApps.OrchardCore.Invoicing.Workflows;
using CrestApps.OrchardCore.Reports.DataSources;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.Invoicing.Estimates;

/// <summary>
/// Starts when a section of an accepted estimate is turned into another record, such as an order or a project:
/// <c>Workflow.Input.SectionId</c>, <c>Target</c> and <c>TargetRef</c> say which and into what.
/// </summary>
public sealed class EstimateSectionConvertedEvent : InvoiceEventActivity
{
    public EstimateSectionConvertedEvent(IStringLocalizer<EstimateSectionConvertedEvent> stringLocalizer)
        : base(stringLocalizer)
    {
    }

    /// <inheritdoc />
    public override string Name => nameof(EstimateSectionConvertedEvent);

    /// <inheritdoc />
    public override LocalizedString DisplayText => S["Estimate Section Converted"];
}
