using CrestApps.OrchardCore.MailingLists.Models;
using CrestApps.OrchardCore.SensitiveData;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.MailingLists.Core.Services;

/// <summary>
/// Keeps the addresses of the consent evidence the way the Mailing Lists settings say
/// (<see cref="MailingListConsentSettings.RemoteAddressMode"/>), through the shared <see cref="IRemoteAddressProtector"/>.
/// </summary>
public sealed class MailingListConsentAddresses
{
    /// <summary>
    /// The purpose the evidence addresses are hashed and encrypted for.
    /// </summary>
    public const string Purpose = "MailingLists.ConsentEvidence";

    /// <summary>
    /// The longest user agent kept as evidence.
    /// </summary>
    public const int MaxUserAgentLength = 512;

    private readonly IRemoteAddressProtector _protector;
    private readonly ISiteService _siteService;

    /// <summary>
    /// Initializes a new instance of the <see cref="MailingListConsentAddresses"/> class.
    /// </summary>
    /// <param name="protector">The shared remote address protector.</param>
    /// <param name="siteService">The site service, for the settings.</param>
    public MailingListConsentAddresses(IRemoteAddressProtector protector, ISiteService siteService)
    {
        _protector = protector;
        _siteService = siteService;
    }

    /// <summary>
    /// Returns how the settings keep the addresses.
    /// </summary>
    /// <returns>The mode.</returns>
    public async Task<RemoteAddressStorageMode> GetModeAsync()
        => (await _siteService.GetSiteSettingsAsync()).GetOrCreate<MailingListConsentSettings>().RemoteAddressMode;

    /// <summary>
    /// Keeps an address the way the settings say.
    /// </summary>
    /// <param name="address">The address as the request gave it.</param>
    /// <param name="cancellationToken">The token that cancels the operation.</param>
    /// <returns>The kept address, or <see langword="null"/>.</returns>
    public async Task<StoredRemoteAddress> StoreAsync(string address, CancellationToken cancellationToken = default)
        => await _protector.StoreAsync(Purpose, address, await GetModeAsync(), cancellationToken);

    /// <summary>
    /// Keeps an address another way, as far as it can (see <see cref="IRemoteAddressProtector.ConvertAsync"/>).
    /// </summary>
    /// <param name="stored">The kept address.</param>
    /// <param name="mode">The new way.</param>
    /// <param name="cancellationToken">The token that cancels the operation.</param>
    /// <returns>The address kept the new way, or <see langword="null"/>.</returns>
    public Task<StoredRemoteAddress> ConvertAsync(StoredRemoteAddress stored, RemoteAddressStorageMode mode, CancellationToken cancellationToken = default)
        => _protector.ConvertAsync(Purpose, stored, mode, cancellationToken);

    /// <summary>
    /// Returns a kept address as it is, when it was kept as it is or encrypted.
    /// </summary>
    /// <param name="stored">The kept address.</param>
    /// <returns>The address, or <see langword="null"/> when it was hashed.</returns>
    public string Reveal(StoredRemoteAddress stored)
        => _protector.Reveal(Purpose, stored);

    /// <summary>
    /// Returns whether a kept address is the given one.
    /// </summary>
    /// <param name="stored">The kept address.</param>
    /// <param name="address">The address to check.</param>
    /// <param name="cancellationToken">The token that cancels the operation.</param>
    /// <returns><see langword="true"/> when they match.</returns>
    public Task<bool> MatchesAsync(StoredRemoteAddress stored, string address, CancellationToken cancellationToken = default)
        => _protector.MatchesAsync(Purpose, stored, address, cancellationToken);

    /// <summary>
    /// Trims a user agent and cuts it to <see cref="MaxUserAgentLength"/>.
    /// </summary>
    /// <param name="userAgent">The user agent.</param>
    /// <returns>The user agent, or <see langword="null"/>.</returns>
    public static string CleanUserAgent(string userAgent)
    {
        if (string.IsNullOrWhiteSpace(userAgent))
        {
            return null;
        }

        var trimmed = userAgent.Trim();

        return trimmed.Length > MaxUserAgentLength ? trimmed[..MaxUserAgentLength] : trimmed;
    }
}
