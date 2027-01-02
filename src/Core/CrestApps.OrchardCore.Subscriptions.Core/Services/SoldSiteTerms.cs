using System.Text.Json;
using CrestApps.Core;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Checkout;
using CrestApps.OrchardCore.Checkout.Services;
using CrestApps.OrchardCore.Core.Services;
using CrestApps.OrchardCore.Parties;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.Payments;
using CrestApps.OrchardCore.Signatures.Models;
using CrestApps.OrchardCore.Signatures.Services;
using CrestApps.OrchardCore.Subscriptions.Core.Models;
using CrestApps.OrchardCore.Waivers.Models;
using CrestApps.OrchardCore.Waivers.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using OrchardCore;
using OrchardCore.Json;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Subscriptions.Core.Services;

/// <summary>
/// The terms the people who buy a site accept: which documents they are, whether they may be sold on for real money, who
/// accepted which version, and the evidence of it. The documents and the signatures are those of Waivers.
/// </summary>
public sealed class SoldSiteTerms
{
    private readonly ICatalog<WaiverDocument> _documents;
    private readonly IWaiverComplianceService _compliance;
    private readonly IWaiverSignatureService _signatures;
    private readonly IAssentEvidenceFactory _evidence;
    private readonly IEnumerable<ICheckoutGatewayModeProvider> _gatewayModes;
    private readonly IClientIPAddressAccessor _addresses;
    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly DocumentJsonSerializerOptions _jsonOptions;
    private readonly ILogger _logger;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="SoldSiteTerms"/> class.
    /// </summary>
    /// <param name="documents">The documents.</param>
    /// <param name="compliance">Knows who signed what.</param>
    /// <param name="signatures">Records a signature.</param>
    /// <param name="evidence">Makes the evidence of an acceptance.</param>
    /// <param name="gatewayModes">The modes of the payment gateways.</param>
    /// <param name="addresses">The address the request came from.</param>
    /// <param name="httpContextAccessor">The current request.</param>
    /// <param name="jsonOptions">The document serializer options.</param>
    /// <param name="logger">The logger.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public SoldSiteTerms(
        ICatalog<WaiverDocument> documents,
        IWaiverComplianceService compliance,
        IWaiverSignatureService signatures,
        IAssentEvidenceFactory evidence,
        IEnumerable<ICheckoutGatewayModeProvider> gatewayModes,
        IClientIPAddressAccessor addresses,
        IHttpContextAccessor httpContextAccessor,
        IOptions<DocumentJsonSerializerOptions> jsonOptions,
        ILogger<SoldSiteTerms> logger,
        IStringLocalizer<SoldSiteTerms> stringLocalizer)
    {
        _documents = documents;
        _compliance = compliance;
        _signatures = signatures;
        _evidence = evidence;
        _gatewayModes = gatewayModes;
        _addresses = addresses;
        _httpContextAccessor = httpContextAccessor;
        _jsonOptions = jsonOptions.Value;
        _logger = logger;
        S = stringLocalizer;
    }

    /// <summary>
    /// Gets the statement a person agrees to, as it is shown next to the box they tick.
    /// </summary>
    public string ConsentText
        => S["I have read these texts and I accept them."];

    /// <summary>
    /// Returns the documents in use that the people who buy a site accept, by name.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    public async Task<IReadOnlyList<WaiverDocument>> ListAsync(CancellationToken cancellationToken = default)
        => (await _documents.GetAllAsync(cancellationToken))
            .Where(document => document.CanBeSigned() && document.TryGet<SiteTermsMetadata>(out var metadata) && metadata.AskBuyers)
            .OrderBy(document => document.Name, StringComparer.CurrentCultureIgnoreCase)
            .ToArray();

    /// <summary>
    /// Returns whether the current version of a document is approved for live sales.
    /// </summary>
    /// <param name="document">The document.</param>
    public static bool IsApproved(WaiverDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);

        return document.GetCurrentVersion() is { } version &&
            document.TryGet<SiteTermsMetadata>(out var metadata) &&
            metadata.ApprovedVersion == version.Number;
    }

    /// <summary>
    /// Returns whether sites may be sold for real money: there are terms, and each is approved.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    public async Task<bool> AreApprovedAsync(CancellationToken cancellationToken = default)
        => await ListAsync(cancellationToken) is { Count: > 0 } documents && documents.All(IsApproved);

    /// <summary>
    /// Returns whether a payment gateway of the site takes real money.
    /// </summary>
    public bool TakesLivePayments()
        => _gatewayModes.Any(gateway => gateway.Mode == GatewayMode.Live);

    /// <summary>
    /// Returns whether a payment with a provider is for real money. One that has no mode of its own, such as paying later,
    /// is, unless the site's gateways are in test mode.
    /// </summary>
    /// <param name="providerKey">The key of the payment provider.</param>
    public bool IsLivePayment(string providerKey)
    {
        var modes = _gatewayModes.ToArray();
        var own = modes.FirstOrDefault(gateway => string.Equals(gateway.Key, providerKey, StringComparison.OrdinalIgnoreCase));

        return own is null
            ? modes.Length == 0 || modes.Any(gateway => gateway.Mode == GatewayMode.Live)
            : own.Mode == GatewayMode.Live;
    }

    /// <summary>
    /// Returns where a user stands with each document.
    /// </summary>
    /// <param name="userId">The id of the user; empty for a visitor, who accepted nothing yet.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    public async Task<IReadOnlyList<WaiverStanding>> GetStandingsAsync(string userId, CancellationToken cancellationToken = default)
    {
        var documents = await ListAsync(cancellationToken);

        if (documents.Count == 0)
        {
            return [];
        }

        var compliance = await _compliance.CheckAsync(new PartyRef(PartyKinds.User, userId), documents.Select(document => document.ItemId), cancellationToken);

        return [.. compliance.Standings];
    }

    /// <summary>
    /// Makes the evidence that the person of this request accepted documents.
    /// </summary>
    /// <param name="documents">The documents, in the version that was shown.</param>
    /// <param name="name">The name of the person, when it is known.</param>
    /// <param name="email">The e-mail address of the person, when it is known.</param>
    /// <param name="userId">The id of the signed-in user, if any.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    public async Task<SiteTermsAcceptance> AcceptAsync(IEnumerable<WaiverDocument> documents, string name, string email, string userId, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(documents);

        var acceptance = new SiteTermsAcceptance();
        var address = (await _addresses.GetIPAddressAsync())?.ToString();
        var userAgent = _httpContextAccessor.HttpContext?.Request.Headers.UserAgent.ToString();

        foreach (var document in documents)
        {
            var version = document.GetCurrentVersion();

            acceptance.Documents.Add(new AcceptedSiteTerms
            {
                DocumentId = document.ItemId,
                VersionNumber = version.Number,
                Evidence = await _evidence.CreateAsync(new AssentCapture
                {
                    Method = AssentMethod.Click,
                    SignerName = name,
                    SignerEmail = email,
                    SignerUserId = userId,
                    DocumentTitle = document.Name,
                    DocumentVersion = version.Number.ToString(System.Globalization.CultureInfo.InvariantCulture),
                    DocumentText = version.Body,
                    KeepDocumentText = true,
                    DocumentFormat = "text/html",
                    ConsentText = ConsentText,
                    RemoteAddress = address,
                    UserAgent = userAgent,
                }, cancellationToken),
            });
        }

        return acceptance;
    }

    /// <summary>
    /// Returns what the buyer of a checkout accepted, or <see langword="null"/>.
    /// </summary>
    /// <param name="session">The checkout.</param>
    public SiteTermsAcceptance Find(ICheckoutFlowSession session)
    {
        ArgumentNullException.ThrowIfNull(session);

        if (!session.SavedSteps.TryGetPropertyValue(SubscriptionConstants.StepKey.SiteTerms, out var node) || node is null)
        {
            return null;
        }

        try
        {
            return node.Deserialize<SiteTermsAcceptance>(_jsonOptions.SerializerOptions);
        }
        catch (JsonException)
        {
            // The buyer accepts them again.
            return null;
        }
    }

    /// <summary>
    /// Keeps what the buyer of a checkout accepted until the purchase is complete.
    /// </summary>
    /// <param name="session">The checkout.</param>
    /// <param name="acceptance">What they accepted.</param>
    public void Keep(ICheckoutFlowSession session, SiteTermsAcceptance acceptance)
    {
        ArgumentNullException.ThrowIfNull(session);

        session.SavedSteps[SubscriptionConstants.StepKey.SiteTerms] = JsonSerializer.SerializeToNode(acceptance, _jsonOptions.SerializerOptions);
    }

    /// <summary>
    /// Records what a person accepted as their signatures. What is recorded already is left alone, so it is safe to call
    /// again.
    /// </summary>
    /// <param name="acceptance">What they accepted.</param>
    /// <param name="userId">The id of their user.</param>
    /// <param name="name">The name to record, when the evidence has none.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    public async Task RecordAsync(SiteTermsAcceptance acceptance, string userId, string name, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(acceptance);
        ArgumentException.ThrowIfNullOrEmpty(userId);

        if (acceptance.Documents is not { Count: > 0 } documents)
        {
            return;
        }

        var party = new PartyRef(PartyKinds.User, userId);
        var recorded = await _signatures.ListForAsync(party, cancellationToken);

        foreach (var accepted in documents)
        {
            if (accepted.Evidence is null ||
                recorded.Any(signature => signature.DocumentId == accepted.DocumentId && signature.VersionNumber == accepted.VersionNumber && signature.SignedUtc == accepted.Evidence.SignedUtc))
            {
                continue;
            }

            accepted.Evidence.SignerUserId = userId;
            accepted.Evidence.SignerParty = party;
            accepted.Evidence.SignerName ??= name;

            var result = await _signatures.SignAsync(new WaiverSignRequest
            {
                DocumentId = accepted.DocumentId,
                VersionNumber = accepted.VersionNumber,
                SignedFor = party,
                SignerUserId = userId,
                SignerName = accepted.Evidence.SignerName ?? accepted.Evidence.SignerEmail,
                Relationship = WaiverSignerRelationship.Self,
                Method = WaiverSignatureMethods.Click,
                Evidence = accepted.Evidence,
            }, cancellationToken);

            if (!result.Succeeded)
            {
                // Such as a document that was deleted since. The checkout keeps the evidence.
                _logger.LogWarning("The acceptance of version {VersionNumber} of the document '{DocumentId}' could not be recorded: {Errors}", accepted.VersionNumber, accepted.DocumentId, string.Join(' ', result.Errors.Select(error => error.ErrorMessage)));
            }
        }
    }
}
