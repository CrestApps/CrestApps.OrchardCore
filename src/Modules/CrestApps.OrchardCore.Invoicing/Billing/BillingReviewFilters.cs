using System.Globalization;
using CrestApps.OrchardCore.Accounts.Services;
using CrestApps.OrchardCore.Invoicing.Core.Indexes;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Invoicing.Services;
using CrestApps.OrchardCore.Invoicing.ViewModels;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.Records;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Options;
using OrchardCore.DisplayManagement;
using OrchardCore.Localization;
using OrchardCore.Modules;
using OrchardCore.Settings;
using YesSql;
using YesSql.Services;

namespace CrestApps.OrchardCore.Invoicing.Billing;

/// <summary>
/// The choices of the billing review's filters, and the names of its sources.
/// </summary>
public sealed class BillingReviewFilters
{
    internal const string Open = "Open";
    internal const string All = "All";

    // How many open items the choices are read from, the newest first.
    private const int FilterRows = 2000;
    private const string AgreementKind = CrestApps.OrchardCore.Agreements.AgreementsConstants.RecordKind;
    private const string ProjectKind = "Project";

    private readonly IRecordDirectory _records;
    private readonly ILocalClock _localClock;
    private readonly ISession _session;
    private readonly BillableItemSourceOptions _sources;
    private readonly IStringLocalizerFactory _localizerFactory;

    internal readonly IStringLocalizer S;

    public BillingReviewFilters(
        IRecordDirectory records,
        ILocalClock localClock,
        ISession session,
        IOptions<BillableItemSourceOptions> sources,
        IStringLocalizerFactory localizerFactory,
        IStringLocalizer<BillingReviewFilters> stringLocalizer)
    {
        _records = records;
        _localClock = localClock;
        _session = session;
        _sources = sources.Value;
        _localizerFactory = localizerFactory;
        S = stringLocalizer;
    }

    /// <summary>
    /// Fills the filters: the customers, agreements, projects and sources of the open items, and the last months.
    /// </summary>
    /// <param name="options">The filters, with what is chosen.</param>
    /// <param name="scope">The accounts the viewer may see.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    public async Task FillAsync(BillingReviewIndexOptions options, AccountScope scope, CancellationToken cancellationToken = default)
    {
        var open = new[] { nameof(BillableReviewState.Pending), nameof(BillableReviewState.Approved), nameof(BillableReviewState.Deferred) };
        var search = _session.QueryIndex<BillableItemReviewIndex>(index => index.ReviewState.IsIn(open), collection: InvoicingConstants.CollectionName);

        if (!scope.All)
        {
            var accounts = scope.AccountIds.ToArray();
            var account = PartyKinds.Account;
            search = search.Where(index => index.PartyKind == account && index.PartyId.IsIn(accounts));
        }

        var rows = (await search
            .OrderByDescending(index => index.Date)
            .Take(FilterRows)
            .ListAsync(cancellationToken)).ToList();

        options.States =
        [
            new SelectListItem(S["Open"], Open, options.State == Open),
            new SelectListItem(S["Waiting"], nameof(BillableReviewState.Pending), options.State == nameof(BillableReviewState.Pending)),
            new SelectListItem(S["Approved"], nameof(BillableReviewState.Approved), options.State == nameof(BillableReviewState.Approved)),
            new SelectListItem(S["Deferred"], nameof(BillableReviewState.Deferred), options.State == nameof(BillableReviewState.Deferred)),
            new SelectListItem(S["Non-billable"], nameof(BillableReviewState.NonBillable), options.State == nameof(BillableReviewState.NonBillable)),
            new SelectListItem(S["Posted"], nameof(BillableReviewState.Posted), options.State == nameof(BillableReviewState.Posted)),
            new SelectListItem(S["All"], All, options.State == All),
        ];

        options.Parties = [new SelectListItem(S["Any account"], string.Empty, string.IsNullOrEmpty(options.Party))];
        options.Parties.AddRange(rows
            .Where(row => !string.IsNullOrEmpty(row.PartyId))
            .GroupBy(row => row.PartyKind + ":" + row.PartyId, StringComparer.Ordinal)
            .Select(group => new SelectListItem(group.First().PartyName ?? group.First().PartyId, group.Key, group.Key == options.Party))
            .OrderBy(item => item.Text, StringComparer.CurrentCultureIgnoreCase));

        var agreements = rows.Where(row => !string.IsNullOrEmpty(row.AgreementId)).Select(row => row.AgreementId).Distinct(StringComparer.Ordinal).ToList();
        var projects = rows.Where(row => !string.IsNullOrEmpty(row.ProjectId)).Select(row => row.ProjectId).Distinct(StringComparer.Ordinal).ToList();
        var titles = await _records.GetSummariesAsync([.. agreements.Select(id => new RecordRef(AgreementKind, id)), .. projects.Select(id => new RecordRef(ProjectKind, id))], cancellationToken);

        options.Agreements = [new SelectListItem(S["Any agreement"], string.Empty, string.IsNullOrEmpty(options.Agreement))];
        options.Agreements.AddRange(agreements
            .Select(id => new SelectListItem(TitleOf(titles, AgreementKind, id), id, id == options.Agreement))
            .OrderBy(item => item.Text, StringComparer.CurrentCultureIgnoreCase));

        options.Projects = [new SelectListItem(S["Any project"], string.Empty, string.IsNullOrEmpty(options.Project))];
        options.Projects.AddRange(projects
            .Select(id => new SelectListItem(TitleOf(titles, ProjectKind, id), id, id == options.Project))
            .OrderBy(item => item.Text, StringComparer.CurrentCultureIgnoreCase));

        options.Sources = [new SelectListItem(S["Any source"], string.Empty, string.IsNullOrEmpty(options.Source))];
        options.Sources.AddRange(rows
            .Select(row => row.SourceType ?? BillingReviewQuery.ManualSource)
            .Append(options.Source)
            .Where(source => !string.IsNullOrEmpty(source))
            .Distinct(StringComparer.Ordinal)
            .Select(source => new SelectListItem(SourceName(source), source, source == options.Source))
            .OrderBy(item => item.Text, StringComparer.CurrentCultureIgnoreCase));

        var today = DateOnly.FromDateTime((await _localClock.GetLocalNowAsync()).DateTime);
        options.Periods = [new SelectListItem(S["Any period"], string.Empty, string.IsNullOrEmpty(options.Period))];

        for (var back = 0; back < 12; back++)
        {
            var month = new DateOnly(today.Year, today.Month, 1).AddMonths(-back);
            var value = month.ToString("yyyy-MM", CultureInfo.InvariantCulture);

            options.Periods.Add(new SelectListItem(month.ToString("Y", CultureInfo.CurrentCulture), value, value == options.Period));
        }
    }

    /// <summary>
    /// The name of a source its module registered (<c>AddBillableItemSource</c>); a source of a module now off shows its type.
    /// </summary>
    /// <param name="source">The source.</param>
    public string SourceName(string source)
        => _sources.Sources.TryGetValue(source, out var registered) ? _localizerFactory.Localize(registered.DisplayName).Value : source;

    private static string TitleOf(IReadOnlyDictionary<RecordRef, RecordSummary> summaries, string kind, string id)
        => string.IsNullOrEmpty(id) ? null : summaries.GetValueOrDefault(new RecordRef(kind, id))?.Title ?? id;
}
