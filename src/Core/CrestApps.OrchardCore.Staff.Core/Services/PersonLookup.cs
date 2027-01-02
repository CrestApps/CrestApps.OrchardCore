using System.Security.Claims;
using CrestApps.OrchardCore.Staff.Services;
using CrestApps.OrchardCore.Users;
using Microsoft.AspNetCore.Identity;
using OrchardCore.Users;

namespace CrestApps.OrchardCore.Staff.Core.Services;

/// <summary>
/// Finds the users of the site by the words people use for them: "me", a user name, an email address, or a name, the one
/// in the staff directory included when there is one. A user's display name is often only the user name.
/// </summary>
public class PersonLookup
{
    private const int MaxNamed = 10;
    private const int MaxSearched = 500;
    private const int MaxStaffSearched = 100;

    private readonly IUserSearchService _userSearchService;
    private readonly UserManager<IUser> _userManager;
    private readonly IStaffDirectory _staffDirectory;

    /// <summary>
    /// Initializes a new instance of the <see cref="PersonLookup"/> class.
    /// </summary>
    /// <param name="userSearchService">The user search service.</param>
    /// <param name="userManager">The user manager.</param>
    /// <param name="staffDirectory">The staff directory, or <see langword="null"/> when its feature is off.</param>
    public PersonLookup(
        IUserSearchService userSearchService,
        UserManager<IUser> userManager,
        IStaffDirectory staffDirectory = null)
    {
        _userSearchService = userSearchService;
        _userManager = userManager;
        _staffDirectory = staffDirectory;
    }

    /// <summary>
    /// Finds the people a text names: the one with that user id, user name or email address, or else everyone whose
    /// display name it is.
    /// </summary>
    /// <param name="reference">The user id, user name, email address or display name.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The people, none when nobody is named so; more than one when people share the display name.</returns>
    public virtual async Task<IReadOnlyList<UserSearchResult>> FindPeopleAsync(string reference, CancellationToken cancellationToken = default)
        => (await SearchPeopleAsync(reference, cancellationToken)).People;

    // Also says whether everyone who could have the name was looked at. When not, one match may not be the only one.
    private async Task<(IReadOnlyList<UserSearchResult> People, bool IsComplete)> SearchPeopleAsync(string reference, CancellationToken cancellationToken)
    {
        reference = reference?.Trim();

        if (string.IsNullOrEmpty(reference))
        {
            return ([], true);
        }

        var user = await _userManager.FindByIdAsync(reference)
            ?? await _userManager.FindByNameAsync(reference)
            ?? (reference.Contains('@') ? await _userManager.FindByEmailAsync(reference) : null);

        if (user is not null)
        {
            return (await GetPeopleAsync([await _userManager.GetUserIdAsync(user)], cancellationToken), true);
        }

        // The search looks at user names and addresses, which mostly hold a part of the name.
        var found = new Dictionary<string, UserSearchResult>(StringComparer.Ordinal);
        var isComplete = true;

        foreach (var word in reference.Split(' ', StringSplitOptions.RemoveEmptyEntries).Where(word => word.Length > 1))
        {
            var matches = await _userSearchService.SearchAsync(new UserSearchQuery { Text = word, MatchEmail = true, MaxResults = MaxSearched }, cancellationToken);

            isComplete &= matches.Count < MaxSearched;

            foreach (var match in matches)
            {
                if (string.Equals(match.DisplayName?.Trim(), reference, StringComparison.OrdinalIgnoreCase))
                {
                    found[match.UserId] = match;
                }
            }
        }

        if (_staffDirectory is not null)
        {
            var members = await _staffDirectory.SearchAsync(reference, requireUser: true, take: MaxStaffSearched, cancellationToken: cancellationToken);

            isComplete &= members.Count < MaxStaffSearched;

            var staff = members
                .Where(member => string.Equals(member.DisplayName?.Trim(), reference, StringComparison.OrdinalIgnoreCase));

            foreach (var match in await GetPeopleAsync(staff.Select(member => member.UserId), cancellationToken))
            {
                found[match.UserId] = match;
            }
        }

        return (found.Values.OrderBy(match => match.UserName, StringComparer.OrdinalIgnoreCase).ToArray(), isComplete);
    }

    /// <summary>
    /// Gets users with the name they go by: the one in the staff directory for staff, otherwise their display name.
    /// </summary>
    /// <param name="userIds">The user ids.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The users that still exist.</returns>
    public virtual async Task<IReadOnlyList<UserSearchResult>> GetPeopleAsync(IEnumerable<string> userIds, CancellationToken cancellationToken = default)
    {
        var people = await _userSearchService.GetAsync(userIds, cancellationToken);

        if (_staffDirectory is not null && people.Count > 0)
        {
            var names = await _staffDirectory.GetNamesByUserIdAsync(people.Select(person => person.UserId), cancellationToken);

            foreach (var person in people)
            {
                if (names.TryGetValue(person.UserId, out var name) && !string.IsNullOrWhiteSpace(name))
                {
                    person.DisplayName = name;
                }
            }
        }

        return people;
    }

    /// <summary>
    /// Finds the person a text names.
    /// </summary>
    /// <param name="reference">The user name, email address, user id or display name, or <c>me</c>.</param>
    /// <param name="caller">The signed-in user.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The person, or a sentence that says why there isn't one.</returns>
    public virtual async Task<(UserSearchResult Person, string Problem)> FindPersonAsync(string reference, ClaimsPrincipal caller, CancellationToken cancellationToken)
    {
        if (IsCaller(reference))
        {
            reference = caller?.FindFirstValue(ClaimTypes.NameIdentifier);
        }

        var (found, isComplete) = await SearchPeopleAsync(reference, cancellationToken);

        if (!isComplete && found.Count <= 1)
        {
            return (null, $"too many users have a part of the name '{reference}' to be sure who is meant. Give the user name or the email address{(found.Count == 1 ? $"; one of them is {found[0].UserName}" : null)}.");
        }

        return found.Count switch
        {
            0 => (null, $"no user has the user name, email address or name '{reference}'."),
            1 => (found[0], null),
            _ => (null, $"more than one user is called '{reference}'. Give the user name of one: {string.Join(", ", found.Take(MaxNamed).Select(person => person.UserName))}."),
        };
    }

    /// <summary>
    /// Whether a text names the signed-in user.
    /// </summary>
    /// <param name="reference">The text.</param>
    /// <returns><see langword="true"/> when it is missing or <c>me</c>.</returns>
    public static bool IsCaller(string reference)
        => string.IsNullOrWhiteSpace(reference) || string.Equals(reference.Trim(), "me", StringComparison.OrdinalIgnoreCase);
}
