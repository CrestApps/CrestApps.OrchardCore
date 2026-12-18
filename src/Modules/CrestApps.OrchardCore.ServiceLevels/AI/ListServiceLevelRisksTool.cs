using System.Security.Claims;
using System.Text.Json;
using CrestApps.Core.AI.Extensions;
using CrestApps.OrchardCore.ServiceLevels.Models;
using CrestApps.OrchardCore.ServiceLevels.Services;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.ServiceLevels.AI;

/// <summary>
/// Lists the work whose service-level targets are past due, past their warning point or due soon, the most overdue
/// first, across every kind of record with service levels (tickets, work orders...). The tool checks no permissions: it
/// lists every timer, as the Service-level timers report does for those who manage service level policies, with each
/// record's title and link.
/// </summary>
internal sealed class ListServiceLevelRisksTool : ServiceLevelAIToolBase
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "listServiceLevelRisks";

    private static readonly JsonElement _jsonSchema = Schema(
    """
    {
      "type": "object",
      "properties": {
        "status": {
          "type": "string",
          "enum": ["any", "breached", "atRisk"],
          "description": "breached: past their target. atRisk: past their warning point but not yet due. any (the default): both, plus those due within dueWithinMinutes."
        },
        "dueWithinMinutes": {
          "type": "integer",
          "minimum": 1,
          "maximum": 10080,
          "description": "With status any, also lists the targets due within this many minutes that have not reached their warning point yet."
        },
        "recordKind": {
          "type": "string",
          "description": "Only this kind of record, such as Ticket or WorkOrder."
        },
        "metric": {
          "type": "string",
          "description": "Only this metric, such as FirstResponse, NextResponse or Resolution."
        },
        "page": {
          "type": "integer",
          "minimum": 1,
          "description": "The page, from 1."
        },
        "pageSize": {
          "type": "integer",
          "minimum": 1,
          "maximum": 50,
          "description": "How many to return, 20 by default and at most 50."
        }
      },
      "additionalProperties": false
    }
    """);

    /// <inheritdoc />
    public override string Name => TheName;

    /// <inheritdoc />
    public override string Description => "Lists the work (tickets, work orders...) whose service-level targets are past due or past their warning point, or due within the minutes given, most overdue first: the record, the metric (first response, resolution...), the policy and priority, and when it is or was due. Paused targets are left out.";

    /// <inheritdoc />
    public override JsonElement JsonSchema => _jsonSchema;

    /// <inheritdoc />
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        var providers = ServiceLevelTimerVisibility.ByKind(services.GetServices<IServiceLevelTimerAccessProvider>());

        if (!TryReadPage(services, arguments, providers, out var filter, out var page, out var pageSize))
        {
            return "Give status as any, breached or atRisk.";
        }

        var now = filter.NowUtc;
        var due = services.GetRequiredService<ServiceLevelDueTimers>();
        var skip = (page - 1) * pageSize;
        var total = await due.CountAsync(filter, cancellationToken);
        List<ServiceLevelTimer> timers = [.. await due.ListAsync(filter, skip, pageSize, cancellationToken)];
        var more = skip + timers.Count < total;

        var describer = new ServiceLevelTimerDescriber(services);
        var summaries = await describer.GetSummariesAsync(providers, timers.Select(timer => timer.Subject), cancellationToken);
        var items = new List<object>(timers.Count);

        foreach (var timer in timers)
        {
            var (policyName, metricName, priorityName) = await describer.GetNamesAsync(timer, cancellationToken);
            var dueUtc = DateTime.SpecifyKind(timer.DueUtc, DateTimeKind.Utc);
            var warnUtc = DateTime.SpecifyKind(timer.WarnAtUtc, DateTimeKind.Utc);

            items.Add(new
            {
                record = describer.DescribeRecord(timer.Subject, summaries),
                metric = timer.Metric,
                metricName,
                policyId = timer.PolicyId,
                policyName,
                priority = string.IsNullOrEmpty(timer.Priority) ? null : timer.Priority,
                priorityName,
                status = dueUtc <= now ? "breached" : warnUtc <= now ? "atRisk" : "dueSoon",
                due = await describer.ToLocalAsync(timer.DueUtc),
                warnAt = await describer.ToLocalAsync(timer.WarnAtUtc),
                breachedAt = await describer.ToLocalAsync(timer.BreachedUtc),
                minutesUntilDue = (int)Math.Round((dueUtc - now).TotalMinutes),
                targetMinutes = ServiceLevelTimerDescriber.Minutes(timer.TargetSeconds),
                noBusinessHours = timer.NoBusinessHours ? true : (bool?)null,
            });
        }

        return Json(new
        {
            items,
            page,
            pageSize,
            total,
            more,
            note = UntrustedNote,
        });
    }

    /// <summary>
    /// Reads the page of timers the call asks for. The tool's rule reads it here too, so it checks the records the tool
    /// lists.
    /// </summary>
    /// <param name="services">The services of the call.</param>
    /// <param name="arguments">The arguments of the call.</param>
    /// <param name="providers">The modules that say who sees their records, by kind of record.</param>
    /// <param name="filter">The timers to list.</param>
    /// <param name="page">The page, from 1.</param>
    /// <param name="pageSize">The number of timers on a page.</param>
    /// <returns><see langword="false"/> when the status is not one the tool knows.</returns>
    internal static bool TryReadPage(
        IServiceProvider services,
        AIFunctionArguments arguments,
        IReadOnlyDictionary<string, IServiceLevelTimerAccessProvider> providers,
        out ServiceLevelDueFilter filter,
        out int page,
        out int pageSize)
    {
        page = Math.Max(1, arguments.GetFirstValueOrDefault("page", 1));
        pageSize = Math.Clamp(arguments.GetFirstValueOrDefault("pageSize", DefaultPageSize), 1, MaxPageSize);

        if (!TryReadStatus(arguments, out var status))
        {
            filter = default;

            return false;
        }

        var kind = ReadText(arguments, "recordKind");

        // Kinds are matched as stored; the provider's spelling wins, so "ticket" finds Ticket records.
        if (kind is not null && providers.Keys.FirstOrDefault(key => string.Equals(key, kind, StringComparison.OrdinalIgnoreCase)) is { } providerKind)
        {
            kind = providerKind;
        }

        var within = arguments.GetFirstValueOrDefault<int?>("dueWithinMinutes", null) is int minutes and > 0
            ? TimeSpan.FromMinutes(Math.Min(minutes, 10080))
            : (TimeSpan?)null;

        filter = new ServiceLevelDueFilter
        {
            NowUtc = services.GetRequiredService<IClock>().UtcNow,
            Status = status,
            DueWithin = within,
            SubjectKind = kind,
            Metric = ReadText(arguments, "metric"),
        };

        return true;
    }

    private static bool TryReadStatus(AIFunctionArguments arguments, out ServiceLevelDueStatus status)
    {
        var text = ReadText(arguments, "status");

        if (string.Equals(text, "breached", StringComparison.OrdinalIgnoreCase))
        {
            status = ServiceLevelDueStatus.Breached;

            return true;
        }

        if (string.Equals(text, "atRisk", StringComparison.OrdinalIgnoreCase))
        {
            status = ServiceLevelDueStatus.AtRisk;

            return true;
        }

        status = ServiceLevelDueStatus.Any;

        return text is null || string.Equals(text, "any", StringComparison.OrdinalIgnoreCase);
    }
}
