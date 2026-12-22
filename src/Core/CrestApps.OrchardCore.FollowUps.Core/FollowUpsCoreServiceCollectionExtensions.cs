using CrestApps.OrchardCore.FollowUps;
using CrestApps.OrchardCore.FollowUps.Core.Services;
using CrestApps.OrchardCore.FollowUps.Models;
using CrestApps.OrchardCore.FollowUps.Services;
using CrestApps.OrchardCore.Parties;
using CrestApps.OrchardCore.Records;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Microsoft.Extensions.DependencyInjection;

/// <summary>
/// Registers the follow-up services.
/// </summary>
public static class FollowUpsCoreServiceCollectionExtensions
{
    /// <summary>
    /// Registers the follow-up service, the kind catalog, the queue of follow-ups and its step runner, the send window
    /// rules, the notice sender and who may see which follow-ups, which the Timeline feature's access service answers.
    /// </summary>
    /// <param name="services">The services.</param>
    /// <returns>The services.</returns>
    public static IServiceCollection AddFollowUpsCore(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.AddTemplatedEmails();
        services.AddRecordDirectory();
        services.AddPartyDirectory();
        services.AddPartyMembership();
        services.TryAddScoped<IFollowUpService, DefaultFollowUpService>();
        services.TryAddScoped<IFollowUpKindCatalog, FollowUpKindCatalog>();
        services.TryAddScoped<IFollowUpNoticeSender, FollowUpNoticeSender>();
        services.TryAddScoped<FollowUpSendWindowService>();
        services.TryAddScoped<FollowUpAnnouncer>();
        services.TryAddScoped<FollowUpRequestedChanges>();
        services.TryAddScoped<FollowUpRecords>();
        services.TryAddScoped<FollowUpAccess>();
        services.TryAddScoped<FollowUpSenders>();
        services.TryAddScoped<FollowUpStepRunner>();
        services.TryAddScoped<FollowUpProcessor>();
        services.TryAddScoped<FollowUpListService>();

        // A follow-up stays on the queue after its last step, as the record of what was sent.
        services.AddLeasedWorkQueue<FollowUp>(options =>
        {
            options.CollectionName = FollowUpsConstants.CollectionName;
            options.MaxAttempts = 10;
            options.RemoveCompletedItems = false;
        });

        return services;
    }
}
