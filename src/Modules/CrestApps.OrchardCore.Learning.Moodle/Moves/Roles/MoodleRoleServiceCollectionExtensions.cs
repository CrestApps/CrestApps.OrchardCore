using CrestApps.OrchardCore.Learning.Moodle.Core.Moves;
using CrestApps.OrchardCore.Users.Core;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Learning.Moodle.Moves.Roles;

/// <summary>
/// Registers what moves the roles.
/// </summary>
internal static class MoodleRoleServiceCollectionExtensions
{
    /// <summary>
    /// Adds the roles on the site, in categories and in courses, with the questions about them.
    /// </summary>
    /// <param name="services">The services.</param>
    /// <returns>The same services.</returns>
    public static IServiceCollection AddMoodleRoles(this IServiceCollection services)
    {
        services.AddRoleGrants();
        services.AddScoped<MoodleSiteRoles>();
        services.AddScoped<MoodleCourseStaff>();
        services.AddMoodleMappingSection<MoodleRoleSection>();
        services.AddMoodleRecordCarrier<MoodleRoleCarrier>();

        return services;
    }
}
