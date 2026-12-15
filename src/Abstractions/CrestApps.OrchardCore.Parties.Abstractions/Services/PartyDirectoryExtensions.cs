using CrestApps.OrchardCore.Parties.Models;

namespace CrestApps.OrchardCore.Parties.Services;

/// <summary>
/// Finds the party a person named in a file or a form.
/// </summary>
public static class PartyDirectoryExtensions
{
    /// <summary>
    /// Finds the one party of a kind that a text names: the party whose id it is, or else the parties whose whole name it
    /// is, compared without case. An import uses it to read an account written by name or by id.
    /// </summary>
    /// <param name="directory">The party directory.</param>
    /// <param name="kind">The kind of party, such as <see cref="PartyKinds.Account"/>.</param>
    /// <param name="text">The name or the id.</param>
    /// <param name="cancellationToken">A token to cancel the lookup.</param>
    /// <returns>The party when exactly one matches, and how many matched.</returns>
    public static async Task<PartyLookup> FindOneAsync(this IPartyDirectory directory, string kind, string text, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(directory);

        var value = text?.Trim();

        if (string.IsNullOrEmpty(kind) || string.IsNullOrEmpty(value))
        {
            return new PartyLookup(default, 0);
        }

        var byId = new PartyRef(kind, value);

        if (await directory.GetNameAsync(byId, cancellationToken) is not null)
        {
            return new PartyLookup(byId, 1);
        }

        var matches = (await directory.SearchAsync(kind, value, 10, cancellationToken))
            .Where(option => string.Equals(option.Name?.Trim(), value, StringComparison.OrdinalIgnoreCase))
            .ToList();

        return matches.Count == 1
            ? new PartyLookup(new PartyRef(kind, matches[0].Id), 1)
            : new PartyLookup(default, matches.Count);
    }
}

/// <summary>
/// What <see cref="PartyDirectoryExtensions.FindOneAsync"/> found.
/// </summary>
/// <param name="Party">The party, or an empty reference when none or more than one matched.</param>
/// <param name="Matches">How many parties matched: 0, 1, or more than one.</param>
public sealed record PartyLookup(PartyRef Party, int Matches)
{
    /// <summary>
    /// Gets whether exactly one party matched.
    /// </summary>
    public bool Found => Matches == 1 && !Party.IsEmpty;
}
