using CrestApps.OrchardCore.Telephony;

namespace CrestApps.OrchardCore.Asterisk.Services;

internal sealed partial class AsteriskContactCenterVoiceProvider
{
    /// <inheritdoc/>
    public async ValueTask<string> GetDefaultCallerIdAsync(CancellationToken cancellationToken = default)
        => await GetTelephonyProviderAsync() is IDefaultCallerIdProvider defaults
            ? await defaults.GetDefaultCallerIdAsync(cancellationToken)
            : null;

    // The tenant's own PBX first, then the one the host configured for every tenant.
    private async Task<ITelephonyProvider> GetTelephonyProviderAsync()
        => await _telephonyResolver.GetAsync(AsteriskConstants.ProviderTechnicalName) ??
            await _telephonyResolver.GetAsync(AsteriskConstants.DefaultProviderTechnicalName);
}
