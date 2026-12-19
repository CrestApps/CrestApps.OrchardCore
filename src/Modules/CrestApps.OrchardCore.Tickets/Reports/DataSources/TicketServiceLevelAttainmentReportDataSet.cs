using System.Linq.Expressions;
using System.Runtime.CompilerServices;
using CrestApps.OrchardCore.Reports.DataSources;
using CrestApps.OrchardCore.Reports.Designer.DataSources;
using CrestApps.OrchardCore.ServiceLevels;
using CrestApps.OrchardCore.ServiceLevels.Core.Indexes;
using CrestApps.OrchardCore.ServiceLevels.Models;
using CrestApps.OrchardCore.ServiceLevels.Services;
using CrestApps.OrchardCore.Tickets.Core.Indexes;
using CrestApps.OrchardCore.Tickets.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Localization;
using OrchardCore.DataSources;
using YesSql;
using YesSql.Services;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.Tickets.Reports.DataSources;

/// <summary>
/// Service level attainment of the tickets the reader may see: one row per completed target of a ticket, with its policy
/// (and the policy's goal), metric, priority, account and completion, and whether it was met. Met ÷ completed, grouped by
/// any of them in the Report Builder, is the attainment. A target is met when the work took no longer than it allowed.
/// </summary>
internal sealed class TicketServiceLevelAttainmentReportDataSet : IndexedReportDataSet<ServiceLevelTimer, ServiceLevelTimerIndex, TicketAttainmentRow>, ITicketReportDataSet
{
    /// <summary>
    /// The data set's technical name.
    /// </summary>
    public const string DataSetName = "TicketServiceLevelAttainment";

    // How many rows' accounts are read at a time.
    private const int BatchSize = 200;

    private readonly TicketReportAccess _access;
    private readonly IServiceProvider _services;
    private TicketScopedQuery _scope;
    private TicketReportNames _names;
    private Dictionary<string, ServiceLevelPolicy> _policiesById;

    public TicketServiceLevelAttainmentReportDataSet(
        ISession session,
        IAuthorizationService authorizationService,
        TicketReportAccess access,
        IServiceProvider services,
        IStringLocalizer<TicketServiceLevelAttainmentReportDataSet> stringLocalizer)
        : base(
            new DataSetDescriptor(
                DataSetName,
                stringLocalizer["Ticket service level attainment"],
                stringLocalizer["One row per completed service-level target of a ticket you can see: its policy and goal, metric, priority, account and whether it was met. Sum Met over Completed for the attainment."]),
            session,
            authorizationService,
            ServiceLevelsConstants.CollectionName)
    {
        _access = access;
        _services = services;

        var S = stringLocalizer;
        var target = S["Target"].Value;
        var ticket = S["Ticket"].Value;

        AddField("TimerId", S["Target ID"], DataFieldType.Text, row => row.Timer.ItemId, target).Identifier();
        AddField(TicketReportDataSets.TicketIdField, S["Ticket ID"], DataFieldType.Text, row => row.Timer.Subject.Id, ticket).Identifier(TicketReportDataSets.Ticket());
        AddField("AccountId", S["Account ID"], DataFieldType.Text, row => row.AccountId, ticket);
        AddField("PolicyId", S["Policy ID"], DataFieldType.Text, row => row.Timer.PolicyId, target);
        AddField("Policy", S["Policy"], DataFieldType.Text, row => Policy(row)?.Name ?? row.Timer.PolicyId, target);
        AddField("GoalPercent", S["Policy goal (%)"], DataFieldType.Integer, row => Policy(row)?.AttainmentGoalPercent, target).Description = S["The share of targets the policy aims to meet; empty when it sets no goal."].Value;
        AddField("Metric", S["Metric"], DataFieldType.Text, row => row.Timer.Metric, target);
        AddField("PriorityId", S["Priority ID"], DataFieldType.Text, row => row.Timer.Priority, target);
        AddField("Priority", S["Priority"], DataFieldType.Text, row => _names?.Priority(row.Timer.Priority), target);
        AddField("CompletedUtc", S["Completed"], DataFieldType.DateTime, row => row.Timer.EndedUtc, target);
        AddField("TargetMinutes", S["Target (minutes)"], DataFieldType.Decimal, row => row.Timer.TargetSeconds / 60m, target);
        AddField("ElapsedMinutes", S["Took (minutes)"], DataFieldType.Decimal, row => (row.Timer.ElapsedSeconds ?? 0) / 60m, target).Description = S["In the target's own hours, such as business hours."].Value;
        AddField("Met", S["Met"], DataFieldType.Integer, row => ServiceLevelAttainment.IsMet(row.Timer.ElapsedSeconds ?? 0, row.Timer.TargetSeconds) ? 1 : 0, target).Description = S["1 when the target was met (the work took no longer than it allowed), else 0."].Value;
        AddField("Completed", S["Completed"], DataFieldType.Integer, _ => 1, target).Description = S["Always 1: sum it to count the targets."].Value;

        CompleteDescription();
    }

    protected override bool CanAggregate => false;

    protected override (string Field, Expression<Func<ServiceLevelTimerIndex, DateTime>> Column)? DateColumn => null;

    protected override IReadOnlyDictionary<string, Expression<Func<ServiceLevelTimerIndex, string>>> KeyColumns =>
        new Dictionary<string, Expression<Func<ServiceLevelTimerIndex, string>>>(StringComparer.Ordinal)
        {
            ["TimerId"] = index => index.ItemId,
            [TicketReportDataSets.TicketIdField] = index => index.SubjectId,
        };

    protected override IEnumerable<TicketAttainmentRow> GetRows(ServiceLevelTimer document)
        => [new TicketAttainmentRow(document)];

    public override async Task<bool> CanReadAsync(DataSourceContext context, CancellationToken cancellationToken = default)
        => await _access.GetScopeAsync(context?.User, cancellationToken) is not null;

    protected override async IAsyncEnumerable<TicketAttainmentRow> LoadAsync(DataSourceQuery query, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        _scope = await _access.GetScopeAsync(query?.Context?.User, cancellationToken);

        if (_scope is null)
        {
            yield break;
        }

        _names = await _access.GetNamesAsync(cancellationToken);
        // The policies' names and goals, when Service Levels is on (Tickets brings it, but a data set never fails without it).
        _policiesById = _services.GetService(typeof(IServiceLevelPolicyManager)) is IServiceLevelPolicyManager policies
            ? (await policies.ListByScopeAsync(TicketsConstants.ServiceLevelScope, cancellationToken) ?? []).ToDictionary(policy => policy.ItemId, StringComparer.Ordinal)
            : [];

        var batch = new List<TicketAttainmentRow>(BatchSize);

        await foreach (var row in _access.KeepVisibleAsync(_scope, base.LoadAsync(query, cancellationToken), row => row.Timer.Subject.Id, cancellationToken))
        {
            batch.Add(row);

            if (batch.Count < BatchSize)
            {
                continue;
            }

            foreach (var filled in await WithAccountsAsync(batch, cancellationToken))
            {
                yield return filled;
            }
        }

        foreach (var filled in await WithAccountsAsync(batch, cancellationToken))
        {
            yield return filled;
        }
    }

    protected override Task<Func<IQueryIndex<ServiceLevelTimerIndex>, IQueryIndex<ServiceLevelTimerIndex>>> RestrictAsync(DataSourceContext context, CancellationToken cancellationToken)
    {
        var completed = ServiceLevelTimerState.Completed;

        return Task.FromResult<Func<IQueryIndex<ServiceLevelTimerIndex>, IQueryIndex<ServiceLevelTimerIndex>>>(_scope is null
            ? null
            : rows => rows.Where(index => index.SubjectKind == TicketsConstants.RecordKind && index.State == completed));
    }

    // The accounts of a batch's tickets, read from the tickets' index at once.
    private async Task<List<TicketAttainmentRow>> WithAccountsAsync(List<TicketAttainmentRow> batch, CancellationToken cancellationToken)
    {
        var ids = batch.Select(row => row.Timer.Subject.Id).Distinct(StringComparer.Ordinal).ToArray();
        var accounts = ids.Length == 0
            ? []
            : (await Session.QueryIndex<TicketIndex>(index => index.ContentItemId.IsIn(ids)).ListAsync(cancellationToken))
                .GroupBy(index => index.ContentItemId, StringComparer.Ordinal)
                .ToDictionary(group => group.Key, group => group.First().AccountId, StringComparer.Ordinal);

        var filled = batch.Select(row => row with { AccountId = accounts.GetValueOrDefault(row.Timer.Subject.Id) }).ToList();
        batch.Clear();

        return filled;
    }

    private ServiceLevelPolicy Policy(TicketAttainmentRow row)
        => string.IsNullOrEmpty(row.Timer.PolicyId) ? null : _policiesById?.GetValueOrDefault(row.Timer.PolicyId);
}

/// <summary>
/// A completed target of a ticket, with the ticket's account.
/// </summary>
/// <param name="Timer">The timer.</param>
internal sealed record TicketAttainmentRow(ServiceLevelTimer Timer)
{
    /// <summary>
    /// Gets the ticket's account.
    /// </summary>
    public string AccountId { get; init; }
}
