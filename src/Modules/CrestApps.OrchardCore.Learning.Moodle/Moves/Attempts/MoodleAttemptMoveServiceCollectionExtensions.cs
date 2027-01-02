using CrestApps.OrchardCore.Learning.Moodle.Core.Moves;
using Microsoft.Extensions.DependencyInjection;

using CrestApps.OrchardCore.Learning.Moodle.Moves.CoursePackages;

namespace CrestApps.OrchardCore.Learning.Moodle.Moves.Attempts;

/// <summary>
/// Registers the move of what learners did in activities.
/// </summary>
internal static class MoodleAttemptMoveServiceCollectionExtensions
{
    /// <summary>
    /// Adds the move of quiz attempts, the replies to surveys and the attempts on packages.
    /// </summary>
    /// <param name="services">The services.</param>
    /// <returns>The services.</returns>
    public static IServiceCollection AddMoodleAttempts(this IServiceCollection services)
    {
        services.AddScoped<MoodleSurveyItems>();
        services.AddScoped<MoodleResponses>();
        services.AddScoped<MoodleAttemptAnswers>();
        services.AddMoodleRecordCarrier<MoodleQuizAttemptCarrier>();
        services.AddMoodleRecordCarrier<MoodleFeedbackReplyCarrier>();
        services.AddMoodleRecordCarrier<MoodleChoiceReplyCarrier>();
        services.AddScoped<MoodlePackageItems>();
        services.AddMoodleRecordCarrier<MoodlePackageHistoryCarrier>();

        return services;
    }
}
