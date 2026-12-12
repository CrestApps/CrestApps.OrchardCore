using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.Parties.Services;

namespace CrestApps.OrchardCore.Waivers.Core.Services;

/// <summary>
/// Finds and names dependents, the people guardians signed waivers for who have no record of their own, by the name
/// they were last signed for by.
/// </summary>
internal sealed class DependentPartySource : IPartySource
{
    private readonly WaiverSignatureStore _signatureStore;

    public DependentPartySource(WaiverSignatureStore signatureStore)
    {
        _signatureStore = signatureStore;
    }

    /// <inheritdoc/>
    public string Kind
        => WaiversConstants.DependentPartyKind;

    /// <inheritdoc/>
    public Task<IReadOnlyList<PartyOption>> SearchAsync(string query, int count, CancellationToken cancellationToken = default)
        => _signatureStore.SearchPartiesAsync(Kind, query, count, cancellationToken);

    /// <inheritdoc/>
    public Task<IReadOnlyDictionary<string, string>> GetNamesAsync(IReadOnlyCollection<string> ids, CancellationToken cancellationToken = default)
        => _signatureStore.GetPartyNamesAsync(Kind, ids, cancellationToken);
}

/// <summary>
/// Says who may act for a dependent: the guardians who signed for them.
/// </summary>
internal sealed class DependentPartyMemberSource : IPartyMemberSource
{
    private readonly WaiverSignatureStore _signatureStore;

    public DependentPartyMemberSource(WaiverSignatureStore signatureStore)
    {
        _signatureStore = signatureStore;
    }

    /// <inheritdoc/>
    public string Kind
        => WaiversConstants.DependentPartyKind;

    /// <inheritdoc/>
    public Task<IReadOnlyList<string>> GetMemberUserIdsAsync(PartyRef party, CancellationToken cancellationToken = default)
        => party.Kind == Kind
            ? _signatureStore.ListSignerUserIdsAsync(party, cancellationToken)
            : Task.FromResult<IReadOnlyList<string>>([]);

    /// <inheritdoc/>
    public async Task<IReadOnlyList<PartyRef>> GetPartiesAsync(string userId, CancellationToken cancellationToken = default)
    {
        var signatures = await _signatureStore.ListBySignerAsync(userId, Kind, cancellationToken);

        return signatures
            .Select(signature => signature.SignedFor)
            .Where(party => !party.IsEmpty)
            .Distinct()
            .ToArray();
    }
}
