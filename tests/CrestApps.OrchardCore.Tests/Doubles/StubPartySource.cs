using System.Security.Claims;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.Parties.Services;

namespace CrestApps.OrchardCore.Tests.Doubles;

/// <summary>
/// A kind of party with a fixed list of names, some of which a user may not find.
/// </summary>
/// <param name="kind">The kind.</param>
/// <param name="parties">The parties, by id.</param>
internal sealed class StubPartySource(string kind, params (string Id, string Name)[] parties) : IPartySource
{
    public string Kind => kind;

    public int Searches { get; private set; }

    public HashSet<string> Hidden { get; init; } = [];

    public Task<IReadOnlyList<PartyOption>> SearchAsync(string query, int count, CancellationToken cancellationToken = default)
    {
        Searches++;

        return Task.FromResult<IReadOnlyList<PartyOption>>(
        [
            .. parties
                .Where(party => party.Name.Contains(query ?? string.Empty, StringComparison.OrdinalIgnoreCase))
                .Take(count)
                .Select(party => new PartyOption(party.Id, party.Name)),
        ]);
    }

    public async Task<IReadOnlyList<PartyOption>> SearchAsync(string query, int count, ClaimsPrincipal user, CancellationToken cancellationToken = default)
        => [.. (await SearchAsync(query, count, cancellationToken)).Where(party => !Hidden.Contains(party.Id))];

    public Task<bool> CanFindAsync(string id, ClaimsPrincipal user, CancellationToken cancellationToken = default)
        => Task.FromResult(!Hidden.Contains(id));

    public Task<IReadOnlyDictionary<string, string>> GetNamesAsync(IReadOnlyCollection<string> ids, CancellationToken cancellationToken = default)
        => Task.FromResult<IReadOnlyDictionary<string, string>>(parties.Where(party => ids.Contains(party.Id)).ToDictionary(party => party.Id, party => party.Name));
}
