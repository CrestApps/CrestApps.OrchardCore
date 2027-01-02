using CrestApps.OrchardCore.Learning.Moodle.Drivers;
using CrestApps.OrchardCore.Learning.Moodle.ViewModels;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.DisplayManagement.Handlers;

namespace CrestApps.OrchardCore.Learning.Moodle.Invitations;

/// <summary>
/// Registers what invites the people of a move.
/// </summary>
internal static class MoodleInvitationServiceCollectionExtensions
{
    /// <summary>
    /// Adds the invitations.
    /// </summary>
    /// <param name="services">The services.</param>
    /// <returns>The same services.</returns>
    public static IServiceCollection AddMoodleInvitations(this IServiceCollection services)
    {
        services.AddTemplatedEmails();
        services.AddScoped<MoodleInvitationPeople>();
        services.AddScoped<MoodleInvitationWriter>();
        services.AddScoped<MoodleInvitationService>();
        services.AddOutreachAudienceSource<MoodleInvitationAudienceSource>();
        services.AddOutreachTemplateRenderer<MoodleInvitationRenderer>();
        services.AddOutreachChannelSender<MoodleInvitationSender>();
        services.AddDisplayDriver<MoodleInvitation, MoodleInvitationDisplayDriver>();
        services.AddDisplayDriver<MoodleInvitationRow, MoodleInvitationRowDisplayDriver>();

        return services;
    }
}
