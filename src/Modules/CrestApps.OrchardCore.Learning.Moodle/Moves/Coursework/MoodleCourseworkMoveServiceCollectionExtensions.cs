using CrestApps.OrchardCore.Learning.Moodle.Core.Moves;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Learning.Moodle.Moves.Coursework;

/// <summary>
/// Registers the move of submitted work.
/// </summary>
internal static class MoodleCourseworkMoveServiceCollectionExtensions
{
    /// <summary>
    /// Adds the move of submitted work, its grades and its feedback.
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <returns>The service collection.</returns>
    public static IServiceCollection AddMoodleCoursework(this IServiceCollection services)
    {
        // In this order: a grade asks what became of the work.
        services.AddMoodleRecordCarrier<MoodleSubmissionCarrier>();
        services.AddMoodleRecordCarrier<MoodleTeamWorkCarrier>();
        services.AddMoodleRecordCarrier<MoodleSubmissionGradeCarrier>();
        services.AddMoodleRecordCarrier<MoodleExtensionNotes>();

        return services;
    }
}
