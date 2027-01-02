using CrestApps.OrchardCore.Learning.Moodle.Core.Moves;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Learning.Moodle.Moves.Grades;

/// <summary>
/// Registers what moves the grades.
/// </summary>
internal static class MoodleGradeMoveServiceCollectionExtensions
{
    /// <summary>
    /// Adds the grade books and the grades.
    /// </summary>
    /// <param name="services">The services.</param>
    /// <returns>The same services.</returns>
    public static IServiceCollection AddMoodleGrades(this IServiceCollection services)
    {
        services.AddMoodleMappingSection<MoodleGradeSection>();
        services.AddMoodleRecordCarrier<MoodleGradeItemCarrier>();
        services.AddMoodleRecordCarrier<MoodleGradebookCarrier>();
        services.AddMoodleRecordCarrier<MoodleGradeLetterCarrier>();
        services.AddMoodleRecordCarrier<MoodleGradeCarrier>();

        return services;
    }
}
