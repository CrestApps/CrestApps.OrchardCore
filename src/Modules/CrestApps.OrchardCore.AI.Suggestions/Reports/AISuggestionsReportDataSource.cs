using CrestApps.OrchardCore.Reports.DataSources;
using OrchardCore.DataSources;
using OrchardCore.Localization;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.AI.Suggestions.Reports;

/// <summary>
/// The AI Suggestions data source, for reports and data pipelines: the suggestions the reader may see (their own, or
/// everyone's with <see cref="AISuggestionsPermissions.ViewAllAISuggestions"/>), to report how many were accepted,
/// rejected, applied by a rule and undone, by kind and model.
/// </summary>
public sealed class AISuggestionsReportDataSource : RecordDataSource, IDataSource
{
    private readonly IAISuggestionsReportDataSet[] _dataSets;

    /// <summary>
    /// Initializes a new instance of the <see cref="AISuggestionsReportDataSource"/> class.
    /// </summary>
    /// <param name="dataSets">The data sets.</param>
    public AISuggestionsReportDataSource(IEnumerable<IAISuggestionsReportDataSet> dataSets)
    {
        _dataSets = dataSets.ToArray();
    }

    /// <summary>Gets the name of the data source.</summary>
    public static string Name => "AISuggestions";

    /// <summary>Gets the name people see.</summary>
    public static LocalizationSource DisplayName { get; } = LocalizationSource.Create<AISuggestionsReportDataSource>("AI suggestions");

    /// <summary>Gets what the data source holds.</summary>
    public static LocalizationSource Description { get; } = LocalizationSource.Create<AISuggestionsReportDataSource>("The AI suggestions the reader may see, with their kind, record, model, confidence and whether they were accepted, rejected, applied by a rule or undone.");

    /// <inheritdoc/>
    protected override IEnumerable<IRecordDataSet> DataSets => _dataSets;
}
