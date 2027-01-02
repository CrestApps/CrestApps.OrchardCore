using CrestApps.Core.Services;
using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.ServiceLevels;
using CrestApps.OrchardCore.ServiceLevels.Services;
using CrestApps.OrchardCore.Teams.Services;
using CrestApps.OrchardCore.Tickets.Core.Indexes;
using CrestApps.OrchardCore.Tickets.Core.Services;
using CrestApps.OrchardCore.Tickets.Models;
using CrestApps.OrchardCore.Tickets.Services;
using CrestApps.OrchardCore.YesSql.Core.Upgrades;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.Tickets.Core;

/// <summary>
/// Registers the services of tickets.
/// </summary>
public static class TicketsCoreServiceCollectionExtensions
{
    /// <summary>
    /// Registers the ticket service, the access service and the service-level scope of tickets.
    /// </summary>
    /// <param name="services">The services.</param>
    /// <returns>The services.</returns>
    public static IServiceCollection AddTicketsCore(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        // The settings records, one document per record in the service desk's collection.
        services.TryAddScoped<ICatalog<TicketDesk>, TicketSettingsStore<TicketDesk, TicketDeskIndex>>();
        services.TryAddScoped<ICatalog<TicketStatus>, TicketSettingsStore<TicketStatus, TicketStatusIndex>>();
        services.TryAddScoped<ICatalog<TicketPriority>, TicketSettingsStore<TicketPriority, TicketPriorityIndex>>();
        services.TryAddScoped<ICatalog<TicketView>, TicketSettingsStore<TicketView, TicketViewIndex>>();
        services.TryAddScoped<ICatalog<TicketBoard>, TicketSettingsStore<TicketBoard, TicketBoardIndex>>();

        // Ticket numbers come from the shared number sequence; nothing else in the feature registers it.
        services.AddNumberSequence();
        services.TryAddScoped<ITicketService, DefaultTicketService>();
        services.TryAddScoped<ITicketAccessService, DefaultTicketAccessService>();
        services.AddLazy<ITicketService>();
        services.AddLazy<ITicketAccessService>();
        services.TryAddScoped<ITicketProtectedInformation, DefaultTicketProtectedInformation>();
        services.TryAddScoped<TicketProtectedInformationCleaner>();
        services.TryAddScoped<ITicketCategoryService, TicketCategoryService>();
        services.TryAddScoped<TicketAutoCloser>();
        services.TryAddScoped<TicketBacklogRecorder>();
        services.TryAddScoped<TicketSettingsUsage>();
        services.TryAddScoped<TicketEmailOutbox>();
        services.TryAddScoped<TicketRatingRequests>();

        // Requester e-mails go through the durable templated e-mail outbox, which the E-mail Outbox feature (a
        // dependency of Tickets) registers; the reply an e-mail carries shows its delivery.
        services.AddTemplatedEmailOutboxObserver<TicketEmailDeliveryObserver>();
        services.AddResumableStep<TicketEmailHandOverStep>();
        services.AddResumableStep<TicketSettingsChangesStep>();
        services.AddResumableStep<TicketReindexStep>();
        services.AddResumableStep<TicketCategoryPathsStep>();

        // Ticket links are record links too (WP01-T02): the kinds with their inverses, and the step that copies the links
        // tickets made before; until it is verified the tickets read their own link index.
        services.AddRecordLinks();
        services.AddRecordLinkKind(TicketLinkKinds.Related, TicketLinkKinds.Related, LocalizationSource.Create("Related", typeof(TicketsCoreServiceCollectionExtensions)));
        services.AddRecordLinkKind(TicketLinkKinds.Parent, TicketLinkKinds.Child, LocalizationSource.Create("Parent", typeof(TicketsCoreServiceCollectionExtensions)), LocalizationSource.Create("Child", typeof(TicketsCoreServiceCollectionExtensions)));
        services.AddRecordLinkKind(TicketLinkKinds.Duplicate, TicketLinkKinds.DuplicatedBy, LocalizationSource.Create("Duplicate of", typeof(TicketsCoreServiceCollectionExtensions)), LocalizationSource.Create("Duplicated by", typeof(TicketsCoreServiceCollectionExtensions)));
        services.AddRecordLinkKind(TicketLinkKinds.FollowUpOf, TicketLinkKinds.FollowedUpBy, LocalizationSource.Create("Follow-up of", typeof(TicketsCoreServiceCollectionExtensions)), LocalizationSource.Create("Followed up by", typeof(TicketsCoreServiceCollectionExtensions)));
        services.AddRecordLinkKind(TicketLinkKinds.Problem, TicketLinkKinds.Incident, LocalizationSource.Create("Problem", typeof(TicketsCoreServiceCollectionExtensions)), LocalizationSource.Create("Incident", typeof(TicketsCoreServiceCollectionExtensions)));
        services.AddResumableStep<TicketRecordLinksStep>();
        services.AddServiceLevelPolicyUsage<TicketSettingsUsage>();
        services.TryAddEnumerable(ServiceDescriptor.Scoped<ITeamMemberLoadSource, TicketTeamMemberLoadSource>());
        services.TryAddEnumerable(ServiceDescriptor.Scoped<ITicketObserver, TicketEmailObserver>());
        services.TryAddEnumerable(ServiceDescriptor.Scoped<ITicketObserver, TicketProblemObserver>());
        services.TryAddScoped<TicketProblemCascade>();
        services.TryAddScoped<TicketLinkReader>();
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IServiceLevelObserver, TicketServiceLevelObserver>());
        services.AddTemplatedEmailTemplateSource<TicketEmailTemplateSource>();
        services.AddServiceLevelScope<TicketServiceLevelScope>();
        services.AddServiceLevelTimerAccessProvider<TicketServiceLevelTimerAccess>();

        return services;
    }
}
