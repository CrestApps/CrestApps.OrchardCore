using System.Net;
using CrestApps.OrchardCore.Telephony;
using CrestApps.OrchardCore.Telnyx;
using CrestApps.OrchardCore.Telnyx.Models;
using CrestApps.OrchardCore.Telnyx.Services;
using CrestApps.OrchardCore.Webhooks.Core.Models;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Entities;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.ContactCenter.Simulation;

/// <summary>
/// The carrier behind the real Telnyx adapter: the adapter sends its requests to a simulated API, and gets signed messages at
/// its own endpoint. Nothing leaves the machine.
/// </summary>
public sealed class TelnyxFace : ICarrierFace, IDisposable
{
    internal const string ApiKey = "simulated-key";
    internal const string ConnectionId = "simulated-connection";

    // Who a SIP user name belongs to. Only the newest one of a user is registered.
    private readonly Dictionary<string, string> _phones = new(StringComparer.Ordinal);
    private SimulatedSite _site;
    private HttpClient _client;

    /// <inheritdoc/>
    public string ProviderName => TelnyxConstants.ProviderTechnicalName;

    /// <inheritdoc/>
    public IReadOnlyList<string> Features => [TelnyxConstants.Feature.Area];

    /// <inheritdoc/>
    public IReadOnlyList<string> UnknownRequests => Api?.Unknown ?? [];

    internal SimulatedTelnyxApi Api { get; private set; }

    /// <inheritdoc/>
    public void AddServices(IServiceCollection services)
    {
        services.AddHttpClient<TelnyxApiClient>().ConfigurePrimaryHttpMessageHandler(() => new TelnyxApiHandler(this));
        services.AddHttpClient(TelnyxConstants.ProviderTechnicalName).ConfigurePrimaryHttpMessageHandler(() => new TelnyxApiHandler(this));

        // A run sends the messages of hours in seconds.
        services.Configure<ProviderWebhookIngressOptions>(options => options.RatePermitLimit = 100_000);
    }

    /// <inheritdoc/>
    public async Task SetUpAsync(IServiceProvider services)
    {
        ArgumentNullException.ThrowIfNull(services);

        var protection = services.GetRequiredService<IDataProtectionProvider>();
        var siteService = services.GetRequiredService<ISiteService>();
        var site = await siteService.LoadSiteSettingsAsync();

        site.Alter<TelnyxSettings>(settings =>
        {
            settings.IsEnabled = true;
            settings.ApiKey = protection.CreateProtector(TelnyxConstants.ProtectorName).Protect(ApiKey);
            settings.WebhookPublicKey = protection.CreateProtector(TelnyxConstants.WebhookProtectorName).Protect(TelnyxWebhooks.PublicKey);
            settings.ConnectionId = ConnectionId;
            settings.DefaultOutboundCallerId = SimulatedVoiceProvider.OwnNumber;
            settings.AnsweringMachineDetection = TelnyxAnsweringMachineDetection.Premium;
        });

        await siteService.UpdateSiteSettingsAsync(site);
    }

    /// <inheritdoc/>
    public void Start(SimulatedSite site)
    {
        ArgumentNullException.ThrowIfNull(site);

        _site = site;
        _phones.Clear();
        _client ??= new HttpClient { BaseAddress = site.Address };
        Api = new SimulatedTelnyxApi(site.Carrier, _phones.GetValueOrDefault);
    }

    /// <inheritdoc/>
    public async Task DeliverAsync(CarrierNotice notice, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(notice);

        if (notice is { State: LegState.Ended, Event: null })
        {
            Api.EndRecording(notice.Leg);
            await Api.LeaveAsync(notice.Leg.Id);
        }

        using var request = TelnyxWebhooks.CreateRequest(notice, ConnectionId, _site.Queue.Clock.GetUtcNow());
        using var response = await _client.SendAsync(request, cancellationToken);

        if (response.StatusCode != HttpStatusCode.OK)
        {
            throw new HttpRequestException($"The webhook endpoint answered {(int)response.StatusCode}.");
        }
    }

    /// <inheritdoc/>
    public async Task OpenPhoneAsync(string userId, string connectionId, CancellationToken cancellationToken)
    {
        foreach (var old in _phones.Where(phone => phone.Value == userId).Select(phone => phone.Key).ToArray())
        {
            _phones.Remove(old);
        }

        var sipUserName = $"sim{connectionId}";
        _phones[sipUserName] = userId;
        var now = _site.Queue.Clock.GetUtcNow().UtcDateTime;

        await _site.InScopeAsync(async services =>
        {
            var store = services.GetRequiredService<ITelnyxAgentCredentialStore>();

            await store.CreateAsync(new TelnyxAgentCredential
            {
                UserId = userId,
                CredentialId = $"credential-{connectionId}",
                SipUsername = sipUserName,
                IssuedUtc = now,
                ExpiresUtc = now.AddDays(1),
            }, cancellationToken);
        });

        await _site.InScopeAsync(async services =>
        {
            var store = services.GetRequiredService<ITelnyxAgentCredentialStore>();
            await store.MarkRegisteredAsync(userId, $"credential-{connectionId}", connectionId, now, cancellationToken);
            await store.SetClientCapabilitiesAsync(userId, $"credential-{connectionId}", [TelephonyConstants.SoftPhoneClientCapabilities.HeldOfferLeg], cancellationToken);
        });
    }

    /// <inheritdoc/>
    public Task ClosePhoneAsync(string userId, string connectionId, CancellationToken cancellationToken)
        => _site.InScopeAsync(services => services.GetRequiredService<ITelnyxAgentCredentialStore>()
            .MarkConnectionClosedAsync(userId, connectionId, _site.Queue.Clock.GetUtcNow().UtcDateTime, cancellationToken));

    /// <inheritdoc/>
    public void Dispose()
        => _client?.Dispose();
}
