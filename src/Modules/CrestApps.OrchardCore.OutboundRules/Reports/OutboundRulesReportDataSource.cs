using OrchardCore.DataSources;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.OutboundRules.Reports;

/// <summary>
/// Exposes the decisions about calls and texts, and the refusals people set aside, as a data source of Orchard Core, for
/// reports and data pipelines. Each data set checks that the principal may see the decisions.
/// </summary>
public sealed class OutboundRulesReportDataSource : RecordDataSource, IDataSource
{
    /// <summary>
    /// Initializes a new instance of the <see cref="OutboundRulesReportDataSource"/> class.
    /// </summary>
    /// <param name="decisions">The decisions data set.</param>
    /// <param name="overrides">The overrides data set.</param>
    public OutboundRulesReportDataSource(
        OutboundDecisionsReportDataSet decisions,
        OutboundOverridesReportDataSet overrides)
    {
        DataSets = [decisions, overrides];
    }

    /// <inheritdoc/>
    public static string Name => OutboundRulesReportDataSets.Source;

    /// <inheritdoc/>
    public static LocalizationSource DisplayName { get; } = LocalizationSource.Create<OutboundRulesReportDataSource>("Outbound rules");

    /// <inheritdoc/>
    public static LocalizationSource Description { get; } = LocalizationSource.Create<OutboundRulesReportDataSource>("The calls and texts the calling rules allowed or refused, and the refusals people set aside.");

    /// <inheritdoc/>
    protected override IEnumerable<IRecordDataSet> DataSets { get; }
}
