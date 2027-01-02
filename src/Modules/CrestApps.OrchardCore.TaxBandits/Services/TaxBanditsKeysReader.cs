using CrestApps.OrchardCore.Core.Security;
using CrestApps.OrchardCore.TaxBandits.Models;
using Microsoft.Extensions.Logging;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.TaxBandits.Services;

/// <summary>
/// Reads the keys of the site's TaxBandits account and the PINs of its employers.
/// </summary>
public sealed class TaxBanditsKeysReader
{
    private readonly ISiteService _siteService;
    private readonly IServiceProvider _serviceProvider;
    private readonly ILogger _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="TaxBanditsKeysReader"/> class.
    /// </summary>
    /// <param name="siteService">The site's settings.</param>
    /// <param name="serviceProvider">The tenant's services, which unprotect the keys.</param>
    /// <param name="logger">The logger.</param>
    public TaxBanditsKeysReader(ISiteService siteService, IServiceProvider serviceProvider, ILogger<TaxBanditsKeysReader> logger)
    {
        _siteService = siteService;
        _serviceProvider = serviceProvider;
        _logger = logger;
    }

    /// <summary>
    /// Gets the keys of a console.
    /// </summary>
    /// <param name="isTest">Whether to get the sandbox's.</param>
    /// <returns>The keys, or <see langword="null"/> when one is missing or can't be read.</returns>
    public async Task<TaxBanditsKeys> GetAsync(bool isTest)
    {
        var settings = await _siteService.GetSettingsAsync<TaxBanditsSettings>();

        if ((isTest ? settings.Sandbox : settings.Live) is not { } set || !set.IsConfigured())
        {
            return null;
        }

        var secret = await _serviceProvider.ReadSecretAsync(TaxBanditsConstants.ProtectionPurpose, set.StoredClientSecret, _logger);
        var token = await _serviceProvider.ReadSecretAsync(TaxBanditsConstants.ProtectionPurpose, set.StoredUserToken, _logger);

        return string.IsNullOrEmpty(secret) || string.IsNullOrEmpty(token)
            ? null
            : new TaxBanditsKeys(isTest, set.ClientId.Trim(), secret, token);
    }

    /// <summary>
    /// Gets the PIN an employer's returns are signed with.
    /// </summary>
    /// <param name="settings">The employer's settings.</param>
    /// <returns>The PIN, or <see langword="null"/> when it is missing or can't be read.</returns>
    public Task<string> GetPinAsync(TaxBanditsEmployerSettings settings)
        => _serviceProvider.ReadSecretAsync(TaxBanditsConstants.ProtectionPurpose, settings.StoredPin, _logger);
}
