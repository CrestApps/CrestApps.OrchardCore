using CrestApps.OrchardCore.Core;
using CrestApps.OrchardCore.PersonalData.Core;
using CrestApps.OrchardCore.Signatures.Core.FollowUps;
using CrestApps.OrchardCore.Signatures.Core.Services;
using CrestApps.OrchardCore.Signatures.Services;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Microsoft.Extensions.DependencyInjection;

/// <summary>
/// Registers the Signatures services.
/// </summary>
public static class SignaturesCoreServiceCollectionExtensions
{
    /// <summary>
    /// Adds <see cref="EvidenceAddresses"/>, the one way every kind of evidence (signatures, Mailing Lists' proof of
    /// consent) keeps the network address of a request, on the tenant's remote address protector.
    /// </summary>
    /// <param name="services">The services.</param>
    /// <returns>The services.</returns>
    public static IServiceCollection AddEvidenceAddresses(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.AddTenantRemoteAddressProtector();
        services.TryAddScoped<EvidenceAddresses>();

        return services;
    }

    /// <summary>
    /// Adds the shared evidence of signatures and assent: <see cref="IAssentEvidenceFactory"/> and the
    /// <see cref="EvidenceAddresses"/> it keeps network addresses with. A module that records a signature or an assent
    /// calls it, whether or not the Signatures feature is on; the address mode is read from the Signatures settings.
    /// </summary>
    /// <param name="services">The services.</param>
    /// <returns>The services.</returns>
    public static IServiceCollection AddAssentEvidence(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.AddEvidenceAddresses();
        services.TryAddScoped<IAssentEvidenceFactory, DefaultAssentEvidenceFactory>();

        return services;
    }

    /// <summary>
    /// Adds the signature requests: their store, the signing links, the request service, the certificate service and the
    /// queue of what follows an answer.
    /// </summary>
    /// <param name="services">The services.</param>
    /// <returns>The services.</returns>
    public static IServiceCollection AddSignaturesCore(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.AddAssentEvidence();
        services.AddSignedLinks();
        services.TryAddScoped<SignatureRequestStore>();
        services.TryAddSingleton<SignatureLinkTokens>();
        services.TryAddScoped<SignatureLinks>();
        services.TryAddScoped<SignatureFollowUps>();
        services.AddLeasedWorkQueue<SignatureWork>(options =>
        {
            options.CollectionName = SignatureWork.CollectionName;
            options.MaxAttempts = SignatureFollowUps.MaxAttempts;
            options.RemoveCompletedItems = true;
        });
        services.TryAddScoped<ISignatureRequestService, DefaultSignatureRequestService>();
        services.TryAddScoped<ISignatureCertificateService, DefaultSignatureCertificateService>();
        services.AddPersonalDataContributor<SignaturePersonalDataContributor>();

        return services;
    }
}
