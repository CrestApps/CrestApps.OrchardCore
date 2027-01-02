using CrestApps.OrchardCore.Learning.Moodle.Core.Moves;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Learning.Moodle.Moves.Comparisons;

/// <summary>
/// Registers what compares the site with Moodle.
/// </summary>
internal static class MoodleComparisonServiceCollectionExtensions
{
    public static IServiceCollection AddMoodleComparisons(this IServiceCollection services)
    {
        services.AddScoped<MoodleStoredFiles>();
        services.AddMoodleRecordChecker<MoodlePeopleChecker>();
        services.AddMoodleRecordChecker<MoodleCohortMemberChecker>();
        services.AddMoodleRecordChecker<MoodleGroupMemberChecker>();
        services.AddMoodleRecordChecker<MoodleCourseChecker>();
        services.AddMoodleRecordChecker<MoodleEnrolmentChecker>();
        services.AddMoodleRecordChecker<MoodleActivityCompletionChecker>();
        services.AddMoodleRecordChecker<MoodleQuizAttemptChecker>();
        services.AddMoodleRecordChecker<MoodleQuizGradeChecker>();
        services.AddMoodleRecordChecker<MoodleFeedbackReplyChecker>();
        services.AddMoodleRecordChecker<MoodleChoiceReplyChecker>();
        services.AddMoodleRecordChecker<MoodlePackageHistoryChecker>();
        services.AddMoodleRecordChecker<MoodleSubmissionChecker>();
        services.AddMoodleRecordChecker<MoodleTeamWorkChecker>();
        services.AddMoodleRecordChecker<MoodleSubmissionGradeChecker>();
        services.AddMoodleRecordChecker<MoodleGradeChecker>();
        services.AddMoodleRecordChecker<MoodleCourseCompletionChecker>();
        services.AddMoodleUnmovedCheckers();

        return services;
    }
}
