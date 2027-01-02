using CrestApps.OrchardCore.Learning.Moodle.Core.Moves;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Learning.Moodle.Moves.Competencies;

/// <summary>
/// Adds the move of competencies and learning plans.
/// </summary>
internal static class MoodleCompetencyMoveServiceCollectionExtensions
{
    /// <summary>
    /// Adds the move of competencies and learning plans.
    /// </summary>
    /// <param name="services">The services.</param>
    /// <returns>The services.</returns>
    public static IServiceCollection AddMoodleCompetencies(this IServiceCollection services)
        => services
            .AddMoodleMappingSection<MoodleCompetencySection>()
            .AddMoodleRecordCarrier<MoodleSkillCarrier>()
            .AddMoodleRecordCarrier<MoodleCourseSkillCarrier>()
            .AddMoodleRecordCarrier<MoodleSkillRatingCarrier>()
            .AddMoodleRecordCarrier<MoodleCourseRatingNotes>()
            .AddMoodleRecordCarrier<MoodlePathCarrier>()
            .AddMoodleRecordCarrier<MoodlePlanCohortNotes>()
            .AddMoodleRecordCarrier<MoodlePlanCarrier>()
            .AddMoodleRecordChecker<MoodleSkillRatingChecker>()
            .AddMoodleRecordChecker<MoodlePlanChecker>();
}
