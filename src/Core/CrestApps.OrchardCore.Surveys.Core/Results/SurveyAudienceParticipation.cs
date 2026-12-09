using CrestApps.OrchardCore.Users;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Surveys.Core.Results;

/// <summary>
/// The participation of a user audience in an identified survey, as the Survey Participation report reads it: the
/// audience's members (up to <see cref="MaxMembers"/>) and when each last completed the survey in the selected responses.
/// The report and the AI results tool share it; an anonymous survey records no one, so its callers refuse it.
/// </summary>
public sealed class SurveyAudienceParticipation
{
    /// <summary>
    /// The most members read.
    /// </summary>
    public const int MaxMembers = 5000;

    private readonly SurveyResultsQueries _queries;
    private readonly IServiceProvider _serviceProvider;

    /// <summary>
    /// Initializes a new instance of the <see cref="SurveyAudienceParticipation"/> class.
    /// </summary>
    /// <param name="queries">The results queries.</param>
    /// <param name="serviceProvider">The services, for the user audiences when their feature is on.</param>
    public SurveyAudienceParticipation(SurveyResultsQueries queries, IServiceProvider serviceProvider)
    {
        _queries = queries;
        _serviceProvider = serviceProvider;
    }

    /// <summary>
    /// Gets whether user audiences can be read: their feature is on.
    /// </summary>
    public bool IsAvailable
        => _serviceProvider?.GetService<IUserAudienceService>() is not null;

    /// <summary>
    /// Reads the members of an audience and when each last completed the survey among the selected responses.
    /// </summary>
    /// <param name="audienceName">The audience's name.</param>
    /// <param name="scope">The responses read; only the completed ones count.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The members, or <see langword="null"/> when user audiences can't be read.</returns>
    public async Task<SurveyAudienceMembers> ReadAsync(string audienceName, SurveyResultsScope scope, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(scope);

        if (string.IsNullOrEmpty(audienceName) || _serviceProvider?.GetService<IUserAudienceService>() is not { } audiences)
        {
            return null;
        }

        var members = new List<string>();
        int count;

        do
        {
            (count, var page) = await audiences.GetMembersAsync(audienceName, members.Count, SurveysConstants.PageSize, cancellationToken);
            members.AddRange(page);

            if (page.Count == 0)
            {
                break;
            }
        }
        while (members.Count < count && members.Count < MaxMembers);

        var completed = (await _queries.ListRowsAsync(new SurveyResultsScope
        {
            SurveyId = scope.SurveyId,
            VersionNumbers = scope.VersionNumbers,
            FromUtc = scope.FromUtc,
            ToUtc = scope.ToUtc,
            CollectorId = scope.CollectorId,
            ContextKind = scope.ContextKind,
            IncludeTest = scope.IncludeTest,
            CompletedOnly = true,
            Statuses = scope.Statuses,
            ExcludedStatuses = scope.ExcludedStatuses,
            HiddenGroups = scope.HiddenGroups,
            OrderById = scope.OrderById,
        }, cancellationToken))
            .Where(row => !string.IsNullOrEmpty(row.UserId))
            .GroupBy(row => row.UserId, StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => group.Max(row => row.CompletedUtc), StringComparer.Ordinal);

        return new SurveyAudienceMembers(count, members.Distinct(StringComparer.Ordinal).ToList(), completed);
    }
}
