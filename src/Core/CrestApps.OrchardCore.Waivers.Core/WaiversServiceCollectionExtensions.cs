using CrestApps.Core.Services;
using CrestApps.OrchardCore.Parties;
using CrestApps.OrchardCore.PersonalData.Core;
using CrestApps.OrchardCore.Waivers;
using CrestApps.OrchardCore.Waivers.Core.Services;
using CrestApps.OrchardCore.Waivers.Models;
using CrestApps.OrchardCore.Waivers.Services;
using Microsoft.Extensions.DependencyInjection.Extensions;
using OrchardCore.Localization;
using OrchardCore.Security.Permissions;

namespace Microsoft.Extensions.DependencyInjection;

/// <summary>
/// Registers the waiver services.
/// </summary>
public static class WaiversServiceCollectionExtensions
{
    /// <summary>
    /// Adds the stores and managers of waiver documents and signatures, the signature and compliance services,
    /// the dependent party kind guardians sign for, and the signatures' part of a personal data request. The feature that
    /// imports documents and signatures registers their rules (<c>WaiverDocumentHandler</c>, <c>WaiverSignatureHandler</c>),
    /// so a recipe and the editor check the same set.
    /// </summary>
    /// <param name="services">The services.</param>
    /// <returns>The services.</returns>
    public static IServiceCollection AddWaiversCore(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.TryAddScoped<WaiverDocumentStore>();
        services.TryAddScoped<ICatalog<WaiverDocument>>(provider => provider.GetRequiredService<WaiverDocumentStore>());
        services.TryAddScoped<WaiverDocumentManager>();
        services.TryAddScoped<ICatalogManager<WaiverDocument>>(provider => provider.GetRequiredService<WaiverDocumentManager>());

        services.TryAddScoped<WaiverSignatureStore>();
        services.TryAddScoped<ICatalog<WaiverSignature>>(provider => provider.GetRequiredService<WaiverSignatureStore>());
        services.TryAddScoped<WaiverSignatureManager>();
        services.TryAddScoped<ICatalogManager<WaiverSignature>>(provider => provider.GetRequiredService<WaiverSignatureManager>());

        services.AddAssentEvidence();
        services.TryAddScoped<IWaiverSignatureService, WaiverSignatureService>();
        services.TryAddScoped<IWaiverComplianceService, WaiverComplianceService>();

        services.AddPartySource<DependentPartySource>(
            WaiversConstants.DependentPartyKind,
            LocalizationSource.Create("Dependent", typeof(WaiversServiceCollectionExtensions)),
            WaiversPermissions.ViewWaiverSignatures);
        services.AddPartyMemberSource<DependentPartyMemberSource>();
        services.AddPersonalDataContributor<WaiverPersonalDataContributor>();
        services.AddSignatureRequestEraser<WaiverSignatureRequestEraser>();

        return services;
    }

    /// <summary>
    /// Adds the service that sends waivers as signing links. It needs the Signatures feature.
    /// </summary>
    /// <param name="services">The services.</param>
    /// <returns>The services.</returns>
    public static IServiceCollection AddWaiverSigningLinks(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.TryAddScoped<IWaiverSigningLinkService, WaiverSigningLinkService>();

        return services;
    }
}
