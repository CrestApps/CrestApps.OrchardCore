using CrestApps.Core.Services;
using CrestApps.OrchardCore.Ach;
using CrestApps.OrchardCore.Banking.AchOrigination.Core.Services;
using CrestApps.OrchardCore.Banking.AchOrigination.Models;
using CrestApps.OrchardCore.Reports;
using CrestApps.OrchardCore.Reports.Models;
using CrestApps.OrchardCore.SourceAccess;
using Microsoft.Extensions.Localization;
using OrchardCore.Localization;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Banking.AchOrigination.Reports;

/// <summary>
/// The share of each originator's entries the bank returned, against the rates that raise an alert.
/// </summary>
internal sealed class AchReturnRatesReport : IReport
{
    // The Rules measure debits over the last sixty days or two months.
    private const int DefaultDays = 60;

    private static readonly ReportStyle _over = ReportStyle.Create("#991B1B", "#FEE2E2", bold: true);

    private readonly INamedCatalog<AchOriginatorProfile> _profiles;
    private readonly IAchOriginatedFileStore _files;
    private readonly IAchOriginatedEntryStore _entries;
    private readonly ISourceAccessService _access;

    internal readonly IStringLocalizer S;

    public AchReturnRatesReport(
        INamedCatalog<AchOriginatorProfile> profiles,
        IAchOriginatedFileStore files,
        IAchOriginatedEntryStore entries,
        ISourceAccessService access,
        IStringLocalizer<AchReturnRatesReport> stringLocalizer)
    {
        _profiles = profiles;
        _files = files;
        _entries = entries;
        _access = access;
        S = stringLocalizer;
    }

    public static string Name => "ach-return-rates";

    public static LocalizationSource DisplayName { get; } = LocalizationSource.Create<AchReturnRatesReport>("ACH return rates");

    public static LocalizationSource Description { get; } = LocalizationSource.Create<AchReturnRatesReport>("For each ACH originator, the share of the entries sent in the days chosen that the bank returned: unauthorized, administrative and overall, with an alert when a rate passes the originator's limit.");

    public static string Category => ReportsConstants.Categories.ComplianceAudit;

    public static Permission Permission => AchOriginationPermissions.ViewAchFiles;

    public static ReportDefaultDateRange DefaultDateRange { get; } = ReportDefaultDateRange.LastDays(DefaultDays);

    public async Task<ReportDocument> RunAsync(ReportContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        var range = context.Filter.GetDateRange();
        var access = await _access.GetFilterAsync(context.User, SourceAccessLevel.View, cancellationToken);
        var rows = new List<AchReturnRates>();

        foreach (var profile in (await _profiles.GetAllAsync(cancellationToken)).OrderBy(profile => profile.Name, StringComparer.OrdinalIgnoreCase))
        {
            // A file that waits counts as sent for nobody: it would make every rate look lower than it is.
            var unsent = await _files.ListUnsentIdsAsync(profile.ItemId, cancellationToken);

            foreach (var isDebit in new[] { true, false })
            {
                var query = new AchEntryCountQuery
                {
                    ProfileId = profile.ItemId,
                    IsDebit = isDebit,
                    FromUtc = range.FromUtc,
                    ToUtc = range.ToUtc,
                    ExcludedFileIds = unsent,
                    Access = access,
                };
                var sent = await _entries.CountAsync(query, cancellationToken);

                if (sent == 0)
                {
                    continue;
                }

                query.ReturnedOnly = true;

                var returned = await _entries.CountAsync(query, cancellationToken);

                query.ReturnCodes = [.. AchReturnCodes.Unauthorized];

                var unauthorized = await _entries.CountAsync(query, cancellationToken);

                query.ReturnCodes = [.. AchReturnCodes.Administrative];

                rows.Add(new AchReturnRates(profile, isDebit, sent, returned, unauthorized, await _entries.CountAsync(query, cancellationToken)));
            }
        }

        return Build(rows, S);
    }

    internal static ReportDocument Build(IReadOnlyList<AchReturnRates> rows, IStringLocalizer S)
    {
        var alerts = rows.Where(row => row.IsOverAnyLimit).ToList();
        var sent = rows.Sum(row => row.Sent);
        var returned = rows.Sum(row => row.Returned);
        var document = new ReportDocument()
            .Add(ReportSection.ForMetrics(S["Summary"].Value,
            [
                new ReportMetric(S["Entries sent"].Value, ReportFormat.Number(sent)),
                new ReportMetric(S["Entries returned"].Value, ReportFormat.Number(returned)),
                new ReportMetric(S["Overall return rate"].Value, sent == 0 ? "-" : Percent((decimal)returned / sent)),
                new ReportMetric(S["Alerts"].Value, ReportFormat.Number(alerts.Count), S["Originators whose debits pass one of their limits."].Value),
            ]));
        var table = ReportSection.ForTable(S["Return rates by originator"].Value,
            [
                new ReportColumn(S["Originator"].Value),
                new ReportColumn(S["Entries"].Value),
                new ReportColumn(S["Sent"].Value, ReportColumnAlign.End),
                new ReportColumn(S["Returned"].Value, ReportColumnAlign.End),
                new ReportColumn(S["Unauthorized"].Value, ReportColumnAlign.End),
                new ReportColumn(S["Administrative"].Value, ReportColumnAlign.End),
                new ReportColumn(S["Overall"].Value, ReportColumnAlign.End),
                new ReportColumn(S["Alert"].Value),
            ],
            rows.Select(row => Row(row, S)).ToList());

        table.Description = S["Test entries, files not sent or rejected, and payments sent before files were recorded are not counted. The limits are the originator's, and only debits are held to them."].Value;
        table.EmptyMessage = S["No ACH originator sent an entry in these days."].Value;

        return document.Add(table);
    }

    private static ReportRow Row(AchReturnRates rates, IStringLocalizer S)
    {
        var over = new List<string>();

        if (rates.IsOverUnauthorized)
        {
            over.Add(S["Unauthorized over {0}", Percent(rates.Profile.UnauthorizedReturnRateLimit / 100)].Value);
        }

        if (rates.IsOverAdministrative)
        {
            over.Add(S["Administrative over {0}", Percent(rates.Profile.AdministrativeReturnRateLimit / 100)].Value);
        }

        if (rates.IsOverOverall)
        {
            over.Add(S["Overall over {0}", Percent(rates.Profile.OverallReturnRateLimit / 100)].Value);
        }

        var row = new ReportRow(
        [
            rates.Profile.Name,
            rates.IsDebit ? S["Debits"].Value : S["Credits"].Value,
            ReportFormat.Number(rates.Sent),
            ReportFormat.Number(rates.Returned),
            Percent(rates.UnauthorizedRate),
            Percent(rates.AdministrativeRate),
            Percent(rates.OverallRate),
            over.Count == 0 ? "-" : string.Join(", ", over),
        ]);

        if (rates.IsOverUnauthorized)
        {
            row = row.WithCellStyle(4, _over);
        }

        if (rates.IsOverAdministrative)
        {
            row = row.WithCellStyle(5, _over);
        }

        return rates.IsOverOverall ? row.WithCellStyle(6, _over) : row;
    }

    // Two digits after the period: the unauthorized limit is half a percent.
    private static string Percent(decimal share)
        => share.ToString("P2", System.Globalization.CultureInfo.CurrentCulture);
}
