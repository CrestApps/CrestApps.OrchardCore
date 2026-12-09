using System.Globalization;
using System.Text.Json.Nodes;
using CrestApps.OrchardCore.Calendars;
using CrestApps.OrchardCore.Learning.Core.Services;
using CrestApps.OrchardCore.Learning.Xapi.Core;
using CrestApps.OrchardCore.Learning.Xapi.Core.Services;
using CrestApps.OrchardCore.Learning.Xapi.Core.Validation;
using CrestApps.OrchardCore.Learning.Xapi.Models;
using CrestApps.OrchardCore.Learning.Xapi.ViewModels;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Learning.Xapi.Services;

/// <summary>
/// Browses the stored xAPI statements as the Learning statements page and the learning statement AI tools do: the
/// filters a person types (an actor by user name, e-mail or account name, a verb, an activity, a registration, and days
/// in the user's time zone), and each statement's summary and actor, named by the site user an account names.
/// </summary>
public sealed class XapiStatementBrowser
{
    private readonly XapiStatementStore _store;
    private readonly LearnerUserLookup _userLookup;
    private readonly ILocalClock _localClock;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="XapiStatementBrowser"/> class.
    /// </summary>
    public XapiStatementBrowser(
        XapiStatementStore store,
        LearnerUserLookup userLookup,
        ILocalClock localClock,
        IStringLocalizer<XapiStatementBrowser> stringLocalizer)
    {
        _store = store;
        _userLookup = userLookup;
        _localClock = localClock;
        S = stringLocalizer;
    }

    /// <summary>
    /// Lists a page of statements, newest first.
    /// </summary>
    /// <param name="options">The filters a person typed.</param>
    /// <param name="skip">How many statements to skip.</param>
    /// <param name="take">How many statements to list.</param>
    /// <param name="cancellationToken">A token to cancel the call.</param>
    /// <returns>The number of matching statements and the rows of the page.</returns>
    public async Task<(int Count, IReadOnlyList<XapiStatementRow> Rows, XapiStatementAdminFilter Filter)> PageAsync(StatementListOptions options, int skip, int take, CancellationToken cancellationToken = default)
    {
        options ??= new StatementListOptions();

        var filter = new XapiStatementAdminFilter
        {
            Verb = Clean(options.Verb),
            Activity = Clean(options.Activity),
            Registration = XapiFormats.IsUuid(Clean(options.Registration)) ? Clean(options.Registration) : null,
            FromUtc = await LocalDayToUtcAsync(options.From, 0),
            ToUtc = await LocalDayToUtcAsync(options.To, 1),
        };

        await AddActorAsync(filter, Clean(options.Actor));

        // A registration that is not a UUID matches nothing.
        if (!string.IsNullOrEmpty(Clean(options.Registration)) && filter.Registration is null)
        {
            return (0, [], filter);
        }

        var (count, items) = await _store.PageForAdminAsync(filter, Math.Max(0, skip), Math.Max(1, take), cancellationToken);

        return (count, await DescribeAsync(items), filter);
    }

    /// <summary>
    /// Finds one statement by its id.
    /// </summary>
    /// <param name="statementId">The statement's id (a UUID).</param>
    /// <param name="cancellationToken">A token to cancel the call.</param>
    /// <returns>The statement's row, or <see langword="null"/>.</returns>
    public async Task<XapiStatementRow> FindAsync(string statementId, CancellationToken cancellationToken = default)
    {
        var record = XapiFormats.IsUuid(statementId) ? await _store.FindByStatementIdAsync(statementId, cancellationToken) : null;

        return record is null ? null : (await DescribeAsync([record]))[0];
    }

    /// <summary>
    /// Summarizes statements and names their actors: an actor whose account is a user of this site is named by that
    /// user's name.
    /// </summary>
    /// <param name="records">The statements.</param>
    /// <returns>The rows.</returns>
    public async Task<IReadOnlyList<XapiStatementRow>> DescribeAsync(IReadOnlyList<XapiStatementRecord> records)
    {
        var userNames = await _userLookup.GetUserNamesAsync(records.Select(record => record.ActorAccountName).Where(name => !string.IsNullOrEmpty(name)).Distinct());

        return records.Select(record =>
        {
            var statement = JsonNode.Parse(record.Statement).AsObject();
            var summary = XapiStatementSummary.Of(statement);
            var actor = record.ActorAccountName is { } accountName && userNames.TryGetValue(accountName, out var userName)
                ? userName
                : summary.ActorName ?? record.ActorAccountName ?? record.ActorKey ?? S["Anonymous group"].Value;

            return new XapiStatementRow
            {
                Record = record,
                Summary = summary,
                Actor = actor,
            };
        }).ToList();
    }

    private async Task AddActorAsync(XapiStatementAdminFilter filter, string actor)
    {
        if (string.IsNullOrEmpty(actor))
        {
            return;
        }

        if (actor.StartsWith("mailto:", StringComparison.OrdinalIgnoreCase))
        {
            filter.ActorKeys.Add("mbox:" + actor);

            return;
        }

        if (actor.Contains('@'))
        {
            filter.ActorKeys.Add("mbox:mailto:" + actor);
        }

        // A user name names the account a launched course gave the user; otherwise the text is an account name.
        filter.ActorAccountName = await _userLookup.FindUserIdAsync(actor) ?? actor;
    }

    private async Task<DateTime?> LocalDayToUtcAsync(string day, int addDays)
    {
        if (!DateTime.TryParseExact(day, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date))
        {
            return null;
        }

        return await _localClock.ToUtcLenientAsync(DateTime.SpecifyKind(date.AddDays(addDays), DateTimeKind.Unspecified));
    }

    private static string Clean(string value)
        => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
