using System.Text.Json;
using CrestApps.Core.AI.Extensions;
using CrestApps.Core.Data.YesSql;
using CrestApps.Core.Data.YesSql.Indexes.AIChat;
using CrestApps.OrchardCore.AI.Core;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using YesSql;
using YesSql.Services;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.AI.Agent.Analytics;

/// <summary>
/// AI tool that performs query chat session metrics operations.
/// </summary>
public sealed class QueryChatSessionMetricsTool : AIFunction
{
    /// <summary>
    /// The name constant.
    /// </summary>
    public const string TheName = "queryChatSessionMetrics";

    private static readonly JsonElement _jsonSchema = JsonSerializer.Deserialize<JsonElement>(
    """
    {
      "type": "object",
      "properties": {
        "profileId": {
          "type": "string",
          "description": "Optional. Filter metrics to a specific AI profile by its ID."
        },
        "startDateUtc": {
          "type": "string",
          "description": "Optional. Start date in ISO 8601 format (e.g., 2024-01-01T00:00:00Z). Only include sessions that started on or after this date."
        },
        "endDateUtc": {
          "type": "string",
          "description": "Optional. End date in ISO 8601 format (e.g., 2024-12-31T23:59:59Z). Only include sessions that started on or before this date."
        }
      },
      "additionalProperties": false
    }
    """);

    public override string Name => TheName;

    public override string Description =>
        """
        Queries aggregated chat session metrics from the analytics index.
        Returns statistics like total sessions, average messages per session,
        resolution rate, average handle time, token usage, rating distribution,
        and breakdowns by hour-of-day and day-of-week.
        Useful for generating charts and reports about chat performance.
        """;

    public override JsonElement JsonSchema => _jsonSchema;

    /// <summary>
    /// Gets the additional properties for the AI function, such as strict mode configuration.
    /// </summary>
    public override IReadOnlyDictionary<string, object> AdditionalProperties { get; } = new Dictionary<string, object>()
    {
        ["Strict"] = false,
    };

    protected override async ValueTask<object> InvokeCoreAsync(AIFunctionArguments arguments, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(arguments);
        ArgumentNullException.ThrowIfNull(arguments.Services);

        if (!await AgentToolAuthorization.IsAuthorizedAsync(arguments.Services, AIModulePermissions.ViewChatAnalytics))
        {
            return AIToolCallerAuthorization.NotAllowedMessage;
        }

        var logger = arguments.Services.GetRequiredService<ILogger<QueryChatSessionMetricsTool>>();

        if (logger.IsEnabled(LogLevel.Debug))
        {
            logger.LogDebug("AI tool '{ToolName}' invoked.", Name);
        }

        var session = arguments.Services.GetRequiredService<ISession>();
        var yesSqlStoreOptions = arguments.Services.GetRequiredService<IOptions<YesSqlStoreOptions>>().Value;

        var query = session.QueryIndex<AIChatSessionMetricsIndex>(collection: yesSqlStoreOptions.AICollectionName);

        if (arguments.TryGetFirstString("profileId", out var profileId) && !string.IsNullOrWhiteSpace(profileId))
        {
            query = query.Where(x => x.ProfileId == profileId);
        }

        if (arguments.TryGetFirstString("startDateUtc", out var startDateStr)
            && DateTime.TryParse(startDateStr, out var startDate))
        {
            query = query.Where(x => x.SessionStartedUtc >= startDate.ToUniversalTime());
        }

        if (arguments.TryGetFirstString("endDateUtc", out var endDateStr)
            && DateTime.TryParse(endDateStr, out var endDate))
        {
            query = query.Where(x => x.SessionStartedUtc <= endDate.ToUniversalTime());
        }

        var metrics = (await query.ListAsync(cancellationToken)).ToList();

        if (metrics.Count == 0)
        {
            logger.LogWarning("AI tool '{ToolName}': no session metrics found for the given filters.", Name);

            return JsonSerializer.Serialize(new { message = "No session metrics found for the given filters.", totalSessions = 0 });
        }

        var totalSessions = metrics.Count;
        var completedSessions = metrics.Where(m => m.SessionEndedUtc.HasValue).ToList();
        var resolvedSessions = metrics.Count(m => m.IsResolved);
        var authenticatedSessions = metrics.Count(m => m.IsAuthenticated);
        var ratingsPositive = metrics.Sum(m => m.ThumbsUpCount);
        var ratingsNegative = metrics.Sum(m => m.ThumbsDownCount);
        var ratingsTotal = ratingsPositive + ratingsNegative;

        var hourDistribution = metrics
            .GroupBy(m => m.HourOfDay)
            .OrderBy(g => g.Key)
            .Select(g => new { hour = g.Key, count = g.Count() })
            .ToList();

        var dayDistribution = metrics
            .GroupBy(m => m.DayOfWeek)
            .OrderBy(g => g.Key)
            .Select(g => new { dayOfWeek = g.Key, count = g.Count() })
            .ToList();

        var result = new
        {
            totalSessions,
            completedSessions = completedSessions.Count,
            resolutionRate = totalSessions > 0 ? Math.Round((double)resolvedSessions / totalSessions * 100, 1) : 0,
            abandonmentRate = totalSessions > 0 ? Math.Round((double)(totalSessions - completedSessions.Count) / totalSessions * 100, 1) : 0,
            authenticatedRate = totalSessions > 0 ? Math.Round((double)authenticatedSessions / totalSessions * 100, 1) : 0,
            averageMessagesPerSession = totalSessions > 0 ? Math.Round(metrics.Average(m => m.MessageCount), 1) : 0,
            averageHandleTimeSeconds = completedSessions.Count > 0 ? Math.Round(completedSessions.Average(m => m.HandleTimeSeconds), 1) : 0,
            averageResponseLatencyMs = totalSessions > 0 ? Math.Round(metrics.Average(m => m.AverageResponseLatencyMs), 1) : 0,
            totalInputTokens = metrics.Sum(m => m.TotalInputTokens),
            totalOutputTokens = metrics.Sum(m => m.TotalOutputTokens),
            averageInputTokensPerSession = totalSessions > 0 ? Math.Round(metrics.Average(m => m.TotalInputTokens), 1) : 0,
            averageOutputTokensPerSession = totalSessions > 0 ? Math.Round(metrics.Average(m => m.TotalOutputTokens), 1) : 0,
            feedback = new
            {
                totalRatings = ratingsTotal,
                thumbsUp = ratingsPositive,
                thumbsDown = ratingsNegative,
                positiveRate = ratingsTotal > 0 ? Math.Round((double)ratingsPositive / ratingsTotal * 100, 1) : 0,
            },
            conversion = GetConversionMetrics(metrics),
            hourOfDayDistribution = hourDistribution,
            dayOfWeekDistribution = dayDistribution,
        };

        if (logger.IsEnabled(LogLevel.Debug))
        {
            logger.LogDebug("AI tool '{ToolName}' completed.", Name);
        }

        return JsonSerializer.Serialize(result);
    }

    private static object GetConversionMetrics(List<AIChatSessionMetricsIndex> metrics)
    {
        var sessionsWithConversion = metrics.Where(m => m.ConversionScore.HasValue && m.ConversionMaxScore.HasValue).ToList();

        if (sessionsWithConversion.Count == 0)
        {
            return new { evaluated = 0 };
        }

        var totalScore = sessionsWithConversion.Sum(m => m.ConversionScore.Value);
        var totalMaxScore = sessionsWithConversion.Sum(m => m.ConversionMaxScore.Value);

        return new
        {
            evaluated = sessionsWithConversion.Count,
            averageConversionRate = totalMaxScore > 0 ? Math.Round((double)totalScore / totalMaxScore * 100, 1) : 0,
            averageScore = sessionsWithConversion.Count > 0 ? Math.Round(sessionsWithConversion.Average(m => m.ConversionScore.Value), 1) : 0,
            averageMaxScore = sessionsWithConversion.Count > 0 ? Math.Round(sessionsWithConversion.Average(m => m.ConversionMaxScore.Value), 1) : 0,
        };
    }
}
