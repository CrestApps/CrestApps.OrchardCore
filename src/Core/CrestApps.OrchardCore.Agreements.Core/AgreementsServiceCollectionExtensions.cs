using CrestApps.Core.Handlers;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Agreements;
using CrestApps.OrchardCore.Agreements.Core.Indexes;
using CrestApps.OrchardCore.Agreements.Core.Models;
using CrestApps.OrchardCore.Agreements.Core.Services;
using CrestApps.OrchardCore.Agreements.Models;
using CrestApps.OrchardCore.Agreements.Services;
using CrestApps.OrchardCore.Core.Services;
using CrestApps.OrchardCore.Parties;
using CrestApps.OrchardCore.PersonalData.Core;
using Microsoft.Extensions.DependencyInjection.Extensions;
using OrchardCore.Localization;

namespace Microsoft.Extensions.DependencyInjection;

/// <summary>
/// Registers the agreement services.
/// </summary>
public static class AgreementsServiceCollectionExtensions
{
    /// <summary>
    /// Adds the agreement store, manager, balance and life cycle. The feature that imports agreements, agreement types
    /// and amendments registers their rules (<c>AgreementHandler</c>, <c>AgreementTypeHandler</c>,
    /// <c>AgreementAmendmentHandler</c>), so a recipe and the editor check the same set.
    /// </summary>
    /// <param name="services">The services.</param>
    /// <returns>The services.</returns>
    public static IServiceCollection AddAgreementsCore(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.TryAddScoped<SiteCalendar>();
        services.TryAddScoped<AgreementStore>();
        services.TryAddScoped<ICatalog<Agreement>>(provider => provider.GetRequiredService<AgreementStore>());
        services.TryAddScoped<AgreementManager>();
        services.TryAddScoped<AgreementPortalService>();
        services.TryAddScoped<IAgreementManager>(provider => provider.GetRequiredService<AgreementManager>());
        services.TryAddScoped<ICatalogManager<Agreement>>(provider => provider.GetRequiredService<AgreementManager>());
        services.TryAddScoped<IAgreementBalanceService, AgreementBalanceService>();
        services.TryAddScoped<AgreementLifecycle>();
        services.TryAddScoped<AgreementTypeStore>();
        services.TryAddScoped<ICatalog<AgreementType>>(provider => provider.GetRequiredService<AgreementTypeStore>());
        services.TryAddScoped<AgreementTypeManager>();
        services.TryAddScoped<IAgreementTypeManager>(provider => provider.GetRequiredService<AgreementTypeManager>());
        services.TryAddScoped<ICatalogManager<AgreementType>>(provider => provider.GetRequiredService<AgreementTypeManager>());
        services.TryAddScoped<IAgreementTypeService, AgreementTypeService>();
        services.TryAddScoped<IAgreementCoverageService, AgreementCoverageService>();
        services.TryAddScoped<AgreementAmendmentStore>();
        services.TryAddScoped<ICatalog<AgreementAmendment>>(provider => provider.GetRequiredService<AgreementAmendmentStore>());
        services.TryAddScoped<ICatalogManager<AgreementAmendment>>(provider => new CatalogManager<AgreementAmendment>(
            provider.GetRequiredService<AgreementAmendmentStore>(),
            provider.GetServices<ICatalogEntryHandler<AgreementAmendment>>(),
            provider.GetRequiredService<Microsoft.Extensions.Logging.ILogger<CatalogManager<AgreementAmendment>>>()));
        services.TryAddScoped<AgreementPeriodCloser>();
        services.TryAddScoped<AgreementChanges>();
        services.TryAddScoped<AgreementNotices>();
        services.TryAddScoped<IAgreementVersionService, AgreementVersionService>();
        services.AddLazy<IAgreementVersionService>();
        services.TryAddScoped<AgreementCommandService>();

        // The notices to agreements' observers, saved with the change they tell of and told once it is committed.
        services.AddLeasedWorkQueue<AgreementNotice>(options =>
        {
            options.CollectionName = AgreementsConstants.CollectionName;
            options.MaxAttempts = 10;
            options.RemoveCompletedItems = true;
        });
        services.TryAddScoped<AgreementProfitabilityService>();
        services.TryAddScoped<IAgreementLifecycleService>(provider => provider.GetRequiredService<AgreementCommandService>());
        services.TryAddScoped<IAgreementRenewalService>(provider => provider.GetRequiredService<AgreementCommandService>());
        services.TryAddScoped<IAgreementAmendmentService>(provider => provider.GetRequiredService<AgreementCommandService>());
        services.TryAddScoped<IAgreementTopUpService>(provider => provider.GetRequiredService<AgreementCommandService>());
        services.TryAddScoped<IAgreementMilestoneService>(provider => provider.GetRequiredService<AgreementCommandService>());
        services.AddHttpContextAccessor();

        // The accounts a person belongs to, for the agreements they see on the storefront.
        services.AddPartyMembership();

        if (!services.Any(descriptor => descriptor.ServiceType == typeof(IAgreementKind) && descriptor.ImplementationInstance is AgreementKindDefinition { Name: AgreementKinds.RecurringService }))
        {
            services
                .AddAgreementKind(AgreementKinds.RecurringService, LocalizationSource.Create("Recurring service", typeof(AgreementsServiceCollectionExtensions)), LocalizationSource.Create("Services billed each period, such as managed services per device.", typeof(AgreementsServiceCollectionExtensions)))
                .AddAgreementKind(AgreementKinds.BlockHours, LocalizationSource.Create("Block of hours", typeof(AgreementsServiceCollectionExtensions)), LocalizationSource.Create("A block of prepaid hours used until it runs out.", typeof(AgreementsServiceCollectionExtensions)))
                .AddAgreementKind(AgreementKinds.Retainer, LocalizationSource.Create("Retainer", typeof(AgreementsServiceCollectionExtensions)), LocalizationSource.Create("An amount of money each period, drawn by the work billed under it.", typeof(AgreementsServiceCollectionExtensions)))
                .AddAgreementKind(AgreementKinds.PerIncident, LocalizationSource.Create("Per incident", typeof(AgreementsServiceCollectionExtensions)), LocalizationSource.Create("A number of incidents, each ticket solved under it counting one.", typeof(AgreementsServiceCollectionExtensions)))
                .AddAgreementKind(AgreementKinds.TimeAndMaterials, LocalizationSource.Create("Time and materials", typeof(AgreementsServiceCollectionExtensions)), LocalizationSource.Create("Work and materials billed as they are used.", typeof(AgreementsServiceCollectionExtensions)))
                .AddAgreementKind(AgreementKinds.FixedPrice, LocalizationSource.Create("Fixed price", typeof(AgreementsServiceCollectionExtensions)), LocalizationSource.Create("A fixed price billed by milestones.", typeof(AgreementsServiceCollectionExtensions)))
                .AddAgreementKind(AgreementKinds.Umbrella, LocalizationSource.Create("Umbrella", typeof(AgreementsServiceCollectionExtensions)), LocalizationSource.Create("Covers what no other agreement of the account covers; it always ranks last.", typeof(AgreementsServiceCollectionExtensions)));
        }

        services.AddNumberSequence();
        services.AddScoped<AgreementPersonalDataEraser>();
        services.AddPersonalDataContributor<AgreementPersonalDataContributor>();

        return services;
    }
}
