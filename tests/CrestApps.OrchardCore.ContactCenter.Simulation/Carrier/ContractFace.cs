using CrestApps.OrchardCore.ContactCenter.Services;
using CrestApps.OrchardCore.Telephony;
using CrestApps.OrchardCore.Telephony.Extensions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace CrestApps.OrchardCore.ContactCenter.Simulation;

/// <summary>
/// The carrier behind the contracts of a provider, with no adapter in between. Most runs use it, because it is the fastest.
/// </summary>
public sealed class ContractFace : ICarrierFace
{
    private SimulatedSite _site;

    /// <inheritdoc/>
    public string ProviderName => SimulatedVoiceProvider.ProviderName;

    /// <inheritdoc/>
    public IReadOnlyList<string> Features => [];

    /// <inheritdoc/>
    public IReadOnlyList<string> UnknownRequests => [];

    /// <inheritdoc/>
    public void AddServices(IServiceCollection services)
    {
        services.AddTelephonyProvider<SimulatedVoiceProvider>(SimulatedVoiceProvider.ProviderName);
        services.AddScoped<SimulatedVoiceProvider>();
        services.AddScoped<IContactCenterVoiceProvider>(provider => provider.GetRequiredService<SimulatedVoiceProvider>());
        services.AddScoped<IAgentPhoneStatusProvider>(provider => provider.GetRequiredService<SimulatedVoiceProvider>());
        services.Replace(ServiceDescriptor.Scoped<IQueueTreatmentProvider>(provider => provider.GetRequiredService<SimulatedVoiceProvider>()));
        services.AddScoped<IDefaultCallerIdProvider>(provider => provider.GetRequiredService<SimulatedVoiceProvider>());
        services.AddScoped<SimulatedCarrierInbox>();
    }

    /// <inheritdoc/>
    public Task SetUpAsync(IServiceProvider services)
        => Task.CompletedTask;

    /// <inheritdoc/>
    public void Start(SimulatedSite site)
        => _site = site;

    /// <inheritdoc/>
    public Task DeliverAsync(CarrierNotice notice, CancellationToken cancellationToken)
        => _site.InScopeAsync(services => services.GetRequiredService<SimulatedCarrierInbox>().HandleAsync(notice, cancellationToken));

    /// <inheritdoc/>
    public Task OpenPhoneAsync(string userId, string connectionId, CancellationToken cancellationToken)
        => Task.CompletedTask;

    /// <inheritdoc/>
    public Task ClosePhoneAsync(string userId, string connectionId, CancellationToken cancellationToken)
        => Task.CompletedTask;
}
