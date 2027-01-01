using CrestApps.OrchardCore.Learning.Moodle.Core.Moves;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Learning.Moodle.Moves.Courses;

/// <summary>
/// Registers what moves the courses.
/// </summary>
internal static class MoodleCourseMoveServiceCollectionExtensions
{
    /// <summary>
    /// Adds the categories and the courses, with the questions about them.
    /// </summary>
    /// <param name="services">The services.</param>
    /// <returns>The same services.</returns>
    public static IServiceCollection AddMoodleCourses(this IServiceCollection services)
    {
        services.AddScoped<MoodleCourseItems>();
        services.AddScoped<MoodleCourseWriter>();
        services.AddMoodleMappingSection<MoodleCourseSection>();
        services.AddMoodleRecordCarrier<MoodleCategoryCarrier>();
        services.AddMoodleRecordCarrier<MoodleCourseCarrier>();
        services.AddMoodleRecordCarrier<MoodleCoursePublisher>();

        return services;
    }
}
