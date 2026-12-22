using CrestApps.OrchardCore.Signatures.Models;
using CrestApps.OrchardCore.Signatures.Services;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.Signatures.Core.Services;

/// <summary>
/// The default <see cref="IAssentEvidenceFactory"/>: the time from the injected clock, the SHA-256 of the document text,
/// the network address kept the way <see cref="SignatureSettings.RemoteAddressMode"/> says, and the site's consent text
/// when the module gives none.
/// </summary>
public sealed class DefaultAssentEvidenceFactory : IAssentEvidenceFactory
{
    private readonly EvidenceAddresses _addresses;
    private readonly ISiteService _siteService;
    private readonly IClock _clock;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="DefaultAssentEvidenceFactory"/> class.
    /// </summary>
    /// <param name="addresses">The helper that keeps addresses.</param>
    /// <param name="siteService">The site service, for the settings.</param>
    /// <param name="clock">The clock.</param>
    /// <param name="stringLocalizer">The localizer of the built-in consent text.</param>
    public DefaultAssentEvidenceFactory(
        EvidenceAddresses addresses,
        ISiteService siteService,
        IClock clock,
        IStringLocalizer<DefaultAssentEvidenceFactory> stringLocalizer)
    {
        _addresses = addresses;
        _siteService = siteService;
        _clock = clock;
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public async Task<AssentEvidence> CreateAsync(AssentCapture capture, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(capture);

        cancellationToken.ThrowIfCancellationRequested();

        var settings = await GetSettingsAsync();
        string consentText;
        int consentVersion;

        if (capture.ConsentText is null)
        {
            (consentText, consentVersion) = GetConsentText(settings);
        }
        else
        {
            // An empty text means the person was shown none: the evidence says nothing they did not see.
            consentText = Clean(capture.ConsentText);
            consentVersion = capture.ConsentTextVersion;
        }

        return new AssentEvidence
        {
            Method = capture.Method,
            SignerName = Clean(capture.SignerName),
            SignerEmail = Clean(capture.SignerEmail),
            SignerUserId = Clean(capture.SignerUserId),
            OtherSignedInUserId = Clean(capture.OtherSignedInUserId),
            RecordedByUserId = Clean(capture.RecordedByUserId),
            SignerParty = capture.SignerParty,
            SignedUtc = DateTime.SpecifyKind(_clock.UtcNow, DateTimeKind.Utc),
            DocumentTitle = Clean(capture.DocumentTitle),
            DocumentVersion = Clean(capture.DocumentVersion),
            DocumentSha256 = string.IsNullOrEmpty(capture.DocumentSha256)
                ? AssentHashing.Sha256(capture.DocumentText)
                : capture.DocumentSha256.ToLowerInvariant(),
            DocumentText = capture.KeepDocumentText ? capture.DocumentText : null,
            DocumentFormat = Clean(capture.DocumentFormat),
            ConsentText = consentText,
            ConsentTextVersion = consentVersion,
            TypedName = capture.Method == AssentMethod.Typed ? Clean(capture.TypedName) : null,
            DrawnImage = capture.Method == AssentMethod.Drawn ? capture.DrawnImage?.Trim() : null,
            UserAgent = EvidenceAddresses.CleanUserAgent(capture.UserAgent),
            Address = _addresses.Store(SignaturesConstants.AddressPurpose, capture.RemoteAddress, settings.RemoteAddressMode),
            SignatureRequestId = Clean(capture.SignatureRequestId),
        };
    }

    /// <inheritdoc/>
    public async Task<(string Text, int Version)> GetConsentTextAsync()
        => GetConsentText(await GetSettingsAsync());

    /// <inheritdoc/>
    public string RevealAddress(AssentEvidence evidence)
        => evidence?.Address is null
            ? null
            : _addresses.Reveal(SignaturesConstants.AddressPurpose, evidence.Address);

    private (string Text, int Version) GetConsentText(SignatureSettings settings)
        => string.IsNullOrWhiteSpace(settings.ConsentText)
            ? (S["I agree to sign this document electronically. My electronic signature means the same as my handwritten signature, and I may ask for a paper copy."].Value, 0)
            : (settings.ConsentText.Trim(), Math.Max(settings.ConsentTextVersion, 1));

    private async Task<SignatureSettings> GetSettingsAsync()
        => (await _siteService.GetSiteSettingsAsync())?.GetOrCreate<SignatureSettings>() ?? new SignatureSettings();

    private static string Clean(string value)
        => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
