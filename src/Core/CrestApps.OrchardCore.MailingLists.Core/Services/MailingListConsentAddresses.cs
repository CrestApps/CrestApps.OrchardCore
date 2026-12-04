using CrestApps.Core.Security;
using CrestApps.OrchardCore.MailingLists.Models;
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
    /// <param name="protector">CrestApps.Core's shared remote address protector.</param>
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
    {
        cancellationToken.ThrowIfCancellationRequested();

        return _protector.Store(Purpose, address, await GetModeAsync());
    }

    /// <summary>
    /// Keeps an address another way, as far as it can (see <see cref="IRemoteAddressProtector.Convert"/>). An encrypted
    /// address that can no longer be decrypted is kept as it is, unless the new mode keeps none.
    /// </summary>
    /// <param name="stored">The kept address.</param>
    /// <param name="mode">The new way.</param>
    /// <returns>The address kept the new way, or <see langword="null"/>.</returns>
    public StoredRemoteAddress Convert(StoredRemoteAddress stored, RemoteAddressStorageMode mode)
    {
        var converted = _protector.Convert(Purpose, stored, mode);

        // An encrypted address that can no longer be decrypted (the Data Protection keys that encrypted it are gone) is
        // kept as it is, so it can still be read if the keys come back: only Disabled clears it.
        return converted is null && stored is { Mode: RemoteAddressStorageMode.Encrypted } && mode != RemoteAddressStorageMode.Disabled
            ? stored
            : converted;
    }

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
    /// <returns><see langword="true"/> when they match.</returns>
    public bool Matches(StoredRemoteAddress stored, string address)
        => _protector.Matches(Purpose, stored, address);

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
