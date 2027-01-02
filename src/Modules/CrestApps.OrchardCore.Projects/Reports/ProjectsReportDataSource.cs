using CrestApps.OrchardCore.Projects.Models;
using CrestApps.OrchardCore.Reports.DataSources;
using OrchardCore.DataSources;
using OrchardCore.Localization;
using YesSql.Services;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.Projects.Reports;

/// <summary>
/// The Projects data source, for reports and data pipelines: the project portfolio, the tasks and milestones, and the
/// budgets. Every data set reads only the projects the reader may see, and money only with
/// <see cref="ProjectsPermissions.ViewProjectFinancials"/>.
/// </summary>
public sealed class ProjectsReportDataSource : RecordDataSource, IDataSource
{
    private readonly IProjectsReportDataSet[] _dataSets;

    /// <summary>
    /// Initializes a new instance of the <see cref="ProjectsReportDataSource"/> class.
    /// </summary>
    /// <param name="dataSets">The data sets.</param>
    public ProjectsReportDataSource(IEnumerable<IProjectsReportDataSet> dataSets)
    {
        _dataSets = dataSets.ToArray();
    }

    /// <summary>
    /// Gets the name of the data source.
    /// </summary>
    public static string Name => "Projects";

    /// <summary>
    /// Gets the name people see.
    /// </summary>
    public static LocalizationSource DisplayName { get; } = LocalizationSource.Create<ProjectsReportDataSource>("Projects");

    /// <summary>
    /// Gets what the data source holds.
    /// </summary>
    public static LocalizationSource Description { get; } = LocalizationSource.Create<ProjectsReportDataSource>("The projects the reader may see: their status, health and dates, their tasks and milestones, and their budgets against actuals.");

    /// <inheritdoc/>
    protected override IEnumerable<IRecordDataSet> DataSets => _dataSets;
}

/// <summary>
/// The project ids of a scope, for an IN clause.
/// </summary>
internal static class ProjectReportScope
{
    // A value no id ever has, so an empty list matches nothing in an IN clause.
    private static readonly string[] _none = ["\u0000"];

    public static string[] Ids(ProjectScope scope)
        => scope.ProjectIds is { Count: > 0 } ? [.. scope.ProjectIds] : _none;
}
