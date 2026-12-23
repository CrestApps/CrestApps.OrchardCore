using CrestApps.Core.Security;
using CrestApps.OrchardCore.MailingLists.Models;
using CrestApps.OrchardCore.Signatures;
using CrestApps.OrchardCore.Signatures.Core.Services;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.MailingLists.Core.Services;

/// <summary>
/// Keeps the addresses of the consent evidence the way the Mailing Lists settings say
/// (<see cref="MailingListConsentSettings.RemoteAddressMode"/>), through the evidence helper Signatures shares
/// (<see cref="EvidenceAddresses"/>), which keeps the addresses of every kind of evidence the same way.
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
    public const int MaxUserAgentLength = SignaturesConstants.MaxUserAgentLength;

    private readonly EvidenceAddresses _addresses;
    private readonly ISiteService _siteService;

    /// <summary>
    /// Initializes a new instance of the <see cref="MailingListConsentAddresses"/> class.
    /// </summary>
    /// <param name="addresses">The shared evidence addresses.</param>
    /// <param name="siteService">The site service, for the settings.</param>
    public MailingListConsentAddresses(EvidenceAddresses addresses, ISiteService siteService)
    {
        _addresses = addresses;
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

        return _addresses.Store(Purpose, address, await GetModeAsync());
    }

    /// <summary>
    /// Keeps an address another way, as far as it can (see <see cref="EvidenceAddresses.Convert"/>). An encrypted
    /// address that can no longer be decrypted is kept as it is, unless the new mode keeps none.
    /// </summary>
    /// <param name="stored">The kept address.</param>
    /// <param name="mode">The new way.</param>
    /// <returns>The address kept the new way, or <see langword="null"/>.</returns>
    public StoredRemoteAddress Convert(StoredRemoteAddress stored, RemoteAddressStorageMode mode)
        => _addresses.Convert(Purpose, stored, mode);

    /// <summary>
    /// Returns a kept address as it is, when it was kept as it is or encrypted.
    /// </summary>
    /// <param name="stored">The kept address.</param>
    /// <returns>The address, or <see langword="null"/> when it was hashed.</returns>
    public string Reveal(StoredRemoteAddress stored)
        => _addresses.Reveal(Purpose, stored);

    /// <summary>
    /// Returns whether a kept address is the given one.
    /// </summary>
    /// <param name="stored">The kept address.</param>
    /// <param name="address">The address to check.</param>
    /// <returns><see langword="true"/> when they match.</returns>
    public bool Matches(StoredRemoteAddress stored, string address)
        => _addresses.Matches(Purpose, stored, address);

    /// <summary>
    /// Trims a user agent and cuts it to <see cref="MaxUserAgentLength"/>.
    /// </summary>
    /// <param name="userAgent">The user agent.</param>
    /// <returns>The user agent, or <see langword="null"/>.</returns>
    public static string CleanUserAgent(string userAgent)
        => EvidenceAddresses.CleanUserAgent(userAgent);
}
