using CrestApps.OrchardCore.Learning.Moodle.Core.Moves;
using CrestApps.OrchardCore.Learning.Moodle.Moves.Cohorts;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Learning.Moodle.Moves.People;

/// <summary>
/// Registers what moves the people.
/// </summary>
internal static class MoodlePeopleServiceCollectionExtensions
{
    /// <summary>
    /// Adds the people and their cohorts, with the questions about them.
    /// </summary>
    /// <param name="services">The services.</param>
    /// <returns>The same services.</returns>
    public static IServiceCollection AddMoodlePeople(this IServiceCollection services)
    {
        services.AddScoped<MoodleMover>();
        services.AddScoped<MoodleUserDirectory>();
        services.AddScoped<MoodleProfileTargets>();
        services.AddScoped<MoodleUserWriter>();
        services.AddScoped<MoodlePasswords>();
        services.AddMoodleMappingSection<MoodlePeopleSection>();
        services.AddMoodleMappingSection<MoodleProfileSection>();
        services.AddMoodleRecordCarrier<MoodlePeopleCarrier>();
        services.AddMoodleMappingSection<MoodleCohortSection>();
        services.AddMoodleRecordCarrier<MoodleCohortCarrier>();
        services.AddMoodleRecordCarrier<MoodleCohortMemberCarrier>();
        services.AddMoodleRecordCarrier<MoodleGroupCarrier>();
        services.AddMoodleRecordCarrier<MoodleGroupMemberCarrier>();

        return services;
    }
}
