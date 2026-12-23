using CrestApps.OrchardCore.PaymentAuthorizations.Models;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.PaymentAuthorizations.Core.Services;

/// <summary>
/// Says until when an authorization that ended is kept.
/// </summary>
public sealed class PaymentAuthorizationRetention
{
    private readonly ISiteService _siteService;

    /// <summary>
    /// Initializes a new instance of the <see cref="PaymentAuthorizationRetention"/> class.
    /// </summary>
    /// <param name="siteService">Holds the settings.</param>
    public PaymentAuthorizationRetention(ISiteService siteService)
    {
        _siteService = siteService;
    }

    /// <summary>
    /// Gets the time an authorization is kept until. It is written on the authorization when it ends, so changing the
    /// setting later never shortens the time of one that ended before.
    /// </summary>
    /// <param name="endedUtc">When it ended, in UTC.</param>
    /// <returns>The time, in UTC.</returns>
    public async Task<DateTime> GetRetainUntilUtcAsync(DateTime endedUtc)
    {
        var settings = await _siteService.GetSettingsAsync<PaymentAuthorizationSettings>();

        return endedUtc.AddYears(Math.Clamp(settings.RetentionYears, 1, PaymentAuthorizationSettings.MaxRetentionYears));
    }
}
