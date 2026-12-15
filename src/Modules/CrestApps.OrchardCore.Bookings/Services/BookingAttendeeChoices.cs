using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.Parties.Services;

namespace CrestApps.OrchardCore.Bookings.Services;

/// <summary>
/// The people a signed-in shopper can say a place is for: themselves, and the parties the registered
/// <see cref="IUserPartySource"/>s say they are or speak for, such as a family's children, each with its name.
/// </summary>
public sealed class BookingAttendeeChoices
{
    // A family, not a directory.
    private const int MaxChoices = 50;

    private readonly IEnumerable<IUserPartySource> _sources;
    private readonly IPartyDirectory _directory;

    public BookingAttendeeChoices(IEnumerable<IUserPartySource> sources, IPartyDirectory directory)
    {
        _sources = sources;
        _directory = directory;
    }

    /// <summary>
    /// Returns the parties a user can choose, with their names, those without a name left out.
    /// </summary>
    /// <param name="userId">The signed-in user, or <see langword="null"/>.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The parties and their names.</returns>
    public async Task<IReadOnlyList<(PartyRef Party, string Name)>> ListAsync(string userId, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrEmpty(userId))
        {
            return [];
        }

        var parties = (await UserParties.GetAsync(_sources, userId, cancellationToken)).Take(MaxChoices).ToList();
        var names = await _directory.GetNamesAsync(parties, cancellationToken);

        return [.. parties
            .Where(party => names.TryGetValue(party, out var name) && !string.IsNullOrWhiteSpace(name))
            .Select(party => (party, names[party]))];
    }

    /// <summary>
    /// Returns whether a party is one the user can choose.
    /// </summary>
    /// <param name="userId">The signed-in user.</param>
    /// <param name="party">The party chosen.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns><see langword="true"/> when it's one of theirs.</returns>
    public async Task<bool> CanChooseAsync(string userId, PartyRef party, CancellationToken cancellationToken = default)
        => !party.IsEmpty &&
            !string.IsNullOrEmpty(userId) &&
            (await UserParties.GetAsync(_sources, userId, cancellationToken)).Contains(party);
}
