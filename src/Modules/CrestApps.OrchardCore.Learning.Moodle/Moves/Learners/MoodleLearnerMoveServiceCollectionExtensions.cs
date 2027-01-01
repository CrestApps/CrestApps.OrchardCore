using CrestApps.OrchardCore.Learning.Core;
using CrestApps.OrchardCore.Learning.Moodle.Core.Moves;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.Learning.Moodle.Moves.Learners;

/// <summary>
/// Registers what moves the learning records.
/// </summary>
internal static class MoodleLearnerMoveServiceCollectionExtensions
{
    /// <summary>
    /// Adds the enrolments and the completions.
    /// </summary>
    /// <param name="services">The services.</param>
    /// <returns>The same services.</returns>
    public static IServiceCollection AddMoodleLearners(this IServiceCollection services)
    {
        services.AddEnrollmentSource(MoodleConstants.Importer, LocalizationSource.Create<MoodleLearners>("Enrolled in Moodle"));
        services.AddScoped<MoodleLearners>();
        services.AddMoodleRecordCarrier<MoodleEnrolmentCarrier>();
        services.AddMoodleRecordCarrier<MoodleActivityCompletionCarrier>();
        services.AddMoodleRecordCarrier<MoodleCourseCompletionCarrier>();

        return services;
    }
}
