using System.Security.Claims;
using CrestApps.OrchardCore.Addresses.Models;
using CrestApps.OrchardCore.Parties.Models;

namespace CrestApps.OrchardCore.Parties.Services;

/// <summary>
/// Finds and names the parties of one kind, such as users or accounts. The module that keeps such records registers one
/// with <see cref="PartiesServiceCollectionExtensions.AddPartySource{TSource}"/>, so pickers and lists in any module
/// find and name them without knowing the module.
/// </summary>
public interface IPartySource
{
    /// <summary>
    /// Gets the kind of party this source finds, one of <see cref="PartyKinds"/> or a kind a module adds.
    /// </summary>
    string Kind { get; }

    /// <summary>
    /// Finds parties whose name starts with or contains the text.
    /// </summary>
    /// <param name="query">The text typed, or empty for the first ones.</param>
    /// <param name="count">The most to return.</param>
    /// <param name="cancellationToken">A token to cancel the search.</param>
    /// <returns>The parties found, by name.</returns>
    Task<IReadOnlyList<PartyOption>> SearchAsync(string query, int count, CancellationToken cancellationToken = default);

    /// <summary>
    /// Finds parties whose name starts with or contains the text, of those a user may find. A source all of whose parties
    /// the permission of its kind opens needs nothing more, which is the default.
    /// </summary>
    /// <param name="query">The text typed, or empty for the first ones.</param>
    /// <param name="count">The most to return.</param>
    /// <param name="user">The user.</param>
    /// <param name="cancellationToken">A token to cancel the search.</param>
    /// <returns>The parties found, by name.</returns>
    Task<IReadOnlyList<PartyOption>> SearchAsync(string query, int count, ClaimsPrincipal user, CancellationToken cancellationToken = default)
        => SearchAsync(query, count, cancellationToken);

    /// <summary>
    /// Determines whether a user who may search this kind may find one party, so that an id they send opens nothing their
    /// search would not. A source all of whose parties the permission of its kind opens says yes, which is the default.
    /// </summary>
    /// <param name="id">The id of the party.</param>
    /// <param name="user">The user.</param>
    /// <param name="cancellationToken">A token to cancel the check.</param>
    /// <returns><see langword="true"/> when they may.</returns>
    Task<bool> CanFindAsync(string id, ClaimsPrincipal user, CancellationToken cancellationToken = default)
        => Task.FromResult(true);

    /// <summary>
    /// Gets the names of parties by their ids. Ids that aren't found are left out.
    /// </summary>
    /// <param name="ids">The ids.</param>
    /// <param name="cancellationToken">A token to cancel the lookup.</param>
    /// <returns>The names by id.</returns>
    Task<IReadOnlyDictionary<string, string>> GetNamesAsync(IReadOnlyCollection<string> ids, CancellationToken cancellationToken = default);

    /// <summary>
    /// Gets how to reach parties: their name, e-mail address and phone number, for the ids that are found. A source
    /// whose parties can't be reached (or that doesn't know how) returns nothing, which is the default.
    /// </summary>
    /// <param name="ids">The ids.</param>
    /// <param name="cancellationToken">A token to cancel the lookup.</param>
    /// <returns>The contact details by id.</returns>
    Task<IReadOnlyDictionary<string, ContactInfo>> GetContactInfoAsync(IReadOnlyCollection<string> ids, CancellationToken cancellationToken = default)
        => Task.FromResult<IReadOnlyDictionary<string, ContactInfo>>(new Dictionary<string, ContactInfo>());

    /// <summary>
    /// Finds the parties whose own e-mail address is this one, whatever its case. A request to export or erase a person's
    /// data finds the records kept for them this way. A source whose parties have no address returns nothing, which is the
    /// default.
    /// </summary>
    /// <param name="email">The e-mail address.</param>
    /// <param name="cancellationToken">A token to cancel the lookup.</param>
    /// <returns>The ids of the parties.</returns>
    Task<IReadOnlyList<string>> FindIdsByEmailAsync(string email, CancellationToken cancellationToken = default)
        => Task.FromResult<IReadOnlyList<string>>([]);
}
