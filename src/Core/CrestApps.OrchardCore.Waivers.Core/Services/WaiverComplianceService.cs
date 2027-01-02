using CrestApps.OrchardCore.Calendars;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.Waivers.Models;
using CrestApps.OrchardCore.Waivers.Services;
using OrchardCore.Modules;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.Waivers.Core.Services;

/// <summary>
/// Answers whether a person has signed what they need, from the documents in use and the signatures given for them.
/// </summary>
internal sealed class WaiverComplianceService : IWaiverComplianceService
{
    private readonly WaiverDocumentStore _documentStore;
    private readonly WaiverSignatureStore _signatureStore;
    private readonly ISiteService _siteService;
    private readonly IClock _clock;

    public WaiverComplianceService(
        WaiverDocumentStore documentStore,
        WaiverSignatureStore signatureStore,
        ISiteService siteService,
        IClock clock)
    {
        _documentStore = documentStore;
        _signatureStore = signatureStore;
        _siteService = siteService;
        _clock = clock;
    }

    /// <inheritdoc/>
    public async Task<WaiverCompliance> CheckAsync(PartyRef party, IEnumerable<string> documentIds = null, CancellationToken cancellationToken = default)
    {
        var ids = documentIds?
            .Where(id => !string.IsNullOrWhiteSpace(id))
            .Select(id => id.Trim())
            .Distinct(StringComparer.Ordinal)
            .ToArray() ?? [];

        IEnumerable<WaiverDocument> documents;

        if (ids.Length > 0)
        {
            var found = (await _documentStore.GetAsync(ids, cancellationToken)).ToDictionary(document => document.ItemId, StringComparer.Ordinal);
            documents = ids.Where(found.ContainsKey).Select(id => found[id]);
        }
        else
        {
            documents = (await _documentStore.ListActiveAsync(cancellationToken)).Where(document => !document.AskOnlyWhereNeeded);
        }

        var needed = documents.Where(document => document.CanBeSigned()).ToArray();

        if (needed.Length == 0)
        {
            return new WaiverCompliance
            {
                Party = party,
            };
        }

        var signatures = party.IsEmpty
            ? []
            : await _signatureStore.ListForPartyAsync(party, needed.Select(document => document.ItemId).ToArray(), cancellationToken);

        var timeZoneId = CalendarTime.NormalizeZoneId((await _siteService.GetSiteSettingsAsync())?.TimeZoneId) ?? "UTC";
        var utcNow = _clock.UtcNow;

        return new WaiverCompliance
        {
            Party = party,
            Standings = needed.Select(document => WaiverStandings.Evaluate(document, signatures, utcNow, timeZoneId)).ToArray(),
        };
    }

    /// <inheritdoc/>
    public async Task<bool> HasSignedAsync(PartyRef party, IEnumerable<string> documentIds = null, CancellationToken cancellationToken = default)
        => (await CheckAsync(party, documentIds, cancellationToken)).IsMet;
}
