using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.Parties.Services;
using CrestApps.OrchardCore.Rates.Services;
using CrestApps.OrchardCore.Records;

namespace CrestApps.OrchardCore.Rates.Services;

/// <summary>
/// The party scope: a card for one account, found and named through the party directory.
/// </summary>
internal sealed class PartyRateScopeProvider : IRateScopeProvider
{
    private readonly IPartyDirectory _parties;

    public PartyRateScopeProvider(IPartyDirectory parties)
    {
        _parties = parties;
    }

    public string ScopeKind => RatesConstants.ScopeKinds.Party;

    public async Task<IReadOnlyList<RateScopeChoice>> SearchAsync(string text, int count, CancellationToken cancellationToken = default)
    {
        if (!_parties.Kinds.Contains(PartyKinds.Account, StringComparer.OrdinalIgnoreCase))
        {
            return [];
        }

        var options = await _parties.SearchAsync(PartyKinds.Account, text, count, cancellationToken);

        return options.Select(option => new RateScopeChoice(new RecordRef(PartyKinds.Account, option.Id), option.Name)).ToList();
    }

    public Task<string> GetDisplayTextAsync(RecordRef scope, CancellationToken cancellationToken = default)
        => scope.IsEmpty ? Task.FromResult<string>(null) : _parties.GetNameAsync(new PartyRef(scope.Kind, scope.Id), cancellationToken);
}
