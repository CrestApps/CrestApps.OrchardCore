using System.Globalization;
using System.Text.Json;
using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.AI.Access;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.Parties.Services;
using CrestApps.OrchardCore.Users.AI.Access;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Users.AI;

/// <summary>
/// Finds people and organizations of every party kind (users, customers, accounts, contacts, staff) by name or email
/// through <see cref="IPartyDirectory.SearchAsync"/>, the directory the owner pickers of other modules use. Kinds this
/// tool does not know, or that the user may not search, are not searched.
/// </summary>
internal sealed class FindPartyTool : UsersAIToolBase
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "findParty";

    /// <summary>
    /// The staff party kind (<c>StaffConstants.PartyKind</c> in the Staff abstractions).
    /// </summary>
    public const string StaffKind = "Staff";

    /// <summary>
    /// How many parties of each kind are returned when no limit is given.
    /// </summary>
    public const int DefaultLimit = 10;

    /// <summary>
    /// The most parties of each kind a call returns.
    /// </summary>
    public const int MaxLimit = 25;

    private static readonly string[] _knownKinds = [PartyKinds.User, PartyKinds.Customer, PartyKinds.Account, PartyKinds.Contact, StaffKind];

    /// <summary>
    /// Gets the kinds the tool searches when a call names none.
    /// </summary>
    public static IReadOnlyList<string> KnownKinds => _knownKinds;

    private static readonly JsonElement _jsonSchema = Schema(
    """
    {
      "type": "object",
      "properties": {
        "query": {
          "type": "string",
          "description": "The name, or part of it, to look for; users and customers also match on email."
        },
        "kind": {
          "type": "string",
          "enum": ["User", "Customer", "Account", "Contact", "Staff"],
          "description": "Only when you are sure of the kind: User (a site user), Customer (a person who shops in the store, never a business), Account (a business), Contact (a person at a business, in the CRM) or Staff (a person who works for this business). Leave it out to search every kind. When nobody of the kind matches, the other kinds are searched too."
        },
        "limit": {
          "type": "integer",
          "minimum": 1,
          "maximum": 25,
          "description": "The most parties of each kind to return, from 1 to 25. Defaults to 10."
        }
      },
      "required": ["query"],
      "additionalProperties": false
    }
    """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Finds people and organizations by name across every party kind (users, customers, business accounts, CRM contacts, staff) in one search, and says which kind each one is. Use it first when the user names someone (\"find Northwind\") and the kind is not clear.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _jsonSchema;

    /// <inheritdoc/>
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, CancellationToken cancellationToken)
    {
        var query = ReadString(arguments, "query");

        if (query is null)
        {
            return "Nothing was searched: give the name to look for in query.";
        }

        var kind = ReadString(arguments, "kind");
        string requested = null;

        if (kind is not null)
        {
            requested = _knownKinds.FirstOrDefault(known => string.Equals(known, kind, StringComparison.OrdinalIgnoreCase));

            if (requested is null)
            {
                return $"Nothing was searched: kind must be one of {string.Join(", ", _knownKinds)}, not '{kind}'.";
            }
        }

        var limit = Math.Clamp(ReadWholeNumber(arguments, "limit") ?? DefaultLimit, 1, MaxLimit);
        var directory = services.GetService<IPartyDirectory>();
        var provided = _knownKinds.Where(known => directory?.Kinds.Contains(known, StringComparer.Ordinal) == true).ToList();

        // The access rule left out the kinds the user may not search.
        var access = arguments.GetAuthorizedRecord<SearchablePartyKinds>();
        var allowed = access?.Kinds;
        var available = allowed is null ? provided : provided.Where(known => allowed.Contains(known, StringComparer.Ordinal)).ToList();
        var kinds = requested is not null ? new[] { requested } : _knownKinds;
        var items = new List<object>();
        var searched = new List<string>();
        var notAvailable = new List<string>();
        var notAllowed = new List<string>();
        var truncated = false;

        await SearchAsync(kinds);

        // The model often guesses the kind wrong, above all a business as a Customer, so nobody found means: look in the rest.
        var isOtherKind = requested is not null && searched.Count > 0 && items.Count == 0;

        if (isOtherKind)
        {
            await SearchAsync(_knownKinds.Where(known => known != requested));
        }

        if (searched.Count == 0)
        {
            return (notAllowed.Count, requested) switch
            {
                (> 0, _) => $"Nothing was searched: the current user may not search {string.Join(", ", notAllowed)} records.",
                (_, not null) => $"Nothing was searched: no enabled feature provides {requested} records on this site.",
                _ => "Nothing was searched: no enabled feature provides people or organizations on this site.",
            };
        }

        return Json(new
        {
            query,
            items,
            total = items.Count,
            truncated,
            searchedKinds = searched,
            notAllowedKinds = notAllowed.Count > 0 ? notAllowed : null,
            notAvailableKinds = requested is not null && notAvailable.Count > 0 ? notAvailable : null,
            message = (items.Count, isOtherKind) switch
            {
                (0, _) => $"Nobody matching '{query}' was found among the {string.Join(", ", searched)} records.",
                (_, true) => $"No {requested} matches '{query}', so the other kinds were searched too: these are of another kind.",
                _ when truncated => $"Only the first {limit} matches of a kind are shown; give more of the name to narrow it.",
                _ => null,
            },
        });

        async Task SearchAsync(IEnumerable<string> partyKinds)
        {
            foreach (var partyKind in partyKinds)
            {
                if (!available.Contains(partyKind, StringComparer.Ordinal))
                {
                    (provided.Contains(partyKind, StringComparer.Ordinal) ? notAllowed : notAvailable).Add(partyKind);

                    continue;
                }

                searched.Add(partyKind);

                var found = await directory.SearchAsync(partyKind, query, limit + 1, access?.User, cancellationToken);

                if (found.Count > limit)
                {
                    truncated = true;
                    found = [.. found.Take(limit)];
                }

                items.AddRange(found.Select(party => new
                {
                    kind = partyKind,
                    id = party.Id,
                    name = party.Name,
                    party = new PartyRef(partyKind, party.Id).ToString(),
                }));
            }
        }
    }

    private static int? ReadWholeNumber(AIFunctionArguments arguments, string name)
        => int.TryParse(ReadString(arguments, name), NumberStyles.Integer, CultureInfo.InvariantCulture, out var value) ? value : null;
}
