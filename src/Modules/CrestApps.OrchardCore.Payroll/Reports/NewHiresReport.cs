using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.Payroll.Services;
using CrestApps.OrchardCore.Reports;
using CrestApps.OrchardCore.Reports.Models;
using Microsoft.Extensions.Localization;
using OrchardCore.Localization;
using OrchardCore.Modules;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Payroll.Reports;

/// <summary>
/// The people hired in a period with the day the state wants each reported by, and whether they were. A tax id never
/// leaves the site this way: only its last characters, for a user who may see tax ids.
/// </summary>
public sealed class NewHiresReport : PayrollReportBase, IReport
{
    private readonly INewHireService _newHires;
    private readonly IEmployerManager _employers;

    /// <summary>
    /// Initializes a new instance of the <see cref="NewHiresReport"/> class.
    /// </summary>
    /// <param name="newHires">Finds the hires.</param>
    /// <param name="employers">The employers.</param>
    /// <param name="reader">Says which employers the user of the report may see.</param>
    /// <param name="localClock">The site's clock.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public NewHiresReport(INewHireService newHires, IEmployerManager employers, PayrollReportReader reader, ILocalClock localClock, IStringLocalizer<NewHiresReport> stringLocalizer)
        : base(reader, localClock, stringLocalizer)
    {
        _newHires = newHires;
        _employers = employers;
    }

    public static string Name => "payroll-new-hires";

    public static LocalizationSource DisplayName { get; } = LocalizationSource.Create<NewHiresReport>("New hires");

    public static LocalizationSource Description { get; } = LocalizationSource.Create<NewHiresReport>("The employees hired in the period, and those hired again after 60 days or more, with the state, the day to report each by and whether it was reported.");

    public static string Category => ReportsConstants.Categories.WorkforcePayroll;

    public static Permission Permission => PayrollPermissions.ManagePayrollFilings;

    public static Permission ExportPermission => PayrollPermissions.ExportPayrollData;

    public static ReportDefaultDateRange DefaultDateRange { get; } = ReportDefaultDateRange.LastDays(30);

    /// <inheritdoc />
    public async Task<ReportDocument> RunAsync(ReportContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        var (_, from, to) = await ReadAsync(context, cancellationToken);
        var scope = await Reader.GetReportScopeAsync(context, PayrollPermissions.ManagePayrollFilings, cancellationToken);

        if (context.Mode == ReportRunMode.Export)
        {
            scope = PayrollReportReader.Intersect(scope, await Reader.GetReportScopeAsync(context, PayrollPermissions.ExportPayrollData, cancellationToken));
        }

        var taxIds = await Reader.GetReportScopeAsync(context, PayrollPermissions.ViewTaxIds, cancellationToken);
        var title = S["New hires"].Value;
        var rows = new List<ReportRow>();

        foreach (var employer in (await _employers.GetAllAsync(cancellationToken)).Where(employer => scope.All || scope.EmployerIds.Contains(employer.ItemId)).OrderBy(employer => employer.Name, StringComparer.CurrentCultureIgnoreCase))
        {
            var seesTaxIds = taxIds.All || taxIds.EmployerIds.Contains(employer.ItemId);

            rows.AddRange((await _newHires.ListHiredAsync(employer, from ?? DateOnly.MinValue, to ?? DateOnly.MaxValue, cancellationToken)).Hires.Select(hire => new ReportRow(
            [
                hire.Name,
                employer.Name,
                Day(hire.HiredOn, context),
                hire.LeftOn is { } left ? Day(left, context) : string.Empty,
                seesTaxIds ? hire.Profile.TaxId?.Hint ?? string.Empty : string.Empty,
                hire.Jurisdiction ?? string.Empty,
                hire.DueDate is { } due ? Day(due, context) : string.Empty,
                hire.Report is { } report ? Day(report.ReportedOn, context) : string.Empty,
                hire.Report?.Reference ?? string.Empty,
            ])));
        }

        if (rows.Count == 0)
        {
            return Empty(context, title, S["Nobody was hired in these days."].Value);
        }

        return new ReportDocument().Add(ReportSection.ForTable(title,
        [
            new(S["Person"].Value), new(S["Employer"].Value), new(S["Hired"].Value), new(S["Left before"].Value), new(S["Tax ID"].Value),
            new(S["State"].Value), new(S["Report by"].Value), new(S["Reported"].Value), new(S["Confirmation number"].Value),
        ], rows));
    }
}
