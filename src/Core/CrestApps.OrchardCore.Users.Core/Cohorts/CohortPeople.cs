using Microsoft.AspNetCore.Identity;
using OrchardCore.Users;

namespace CrestApps.OrchardCore.Users.Core.Cohorts;

/// <summary>
/// Turns the people someone names for a cohort, by user name or e-mail, into users, the same way for the cohort's
/// Members page and the AI tools.
/// </summary>
public static class CohortPeople
{
    /// <summary>
    /// The most people one change names.
    /// </summary>
    public const int MaxPerChange = 2_000;

    /// <summary>
    /// Splits text with one person per line (or separated by commas or semicolons) into the names given, each once.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <returns>The names, trimmed, without blanks and without repeats regardless of case.</returns>
    public static string[] Split(string text)
        => Distinct((text ?? string.Empty).Split(['\r', '\n', ',', ';'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));

    /// <summary>
    /// Keeps each name given once, trimmed and without blanks.
    /// </summary>
    /// <param name="names">The names.</param>
    /// <returns>The names.</returns>
    public static string[] Distinct(IEnumerable<string> names)
        => [.. (names ?? [])
            .Where(name => !string.IsNullOrWhiteSpace(name))
            .Select(name => name.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase)];

    /// <summary>
    /// Finds the user each name stands for: by user name, then by e-mail when it has an @, and first by user id when
    /// <paramref name="matchIds"/> is set (an id from a member list).
    /// </summary>
    /// <param name="userManager">The user manager.</param>
    /// <param name="names">The names, as <see cref="Split"/> or <see cref="Distinct"/> return them.</param>
    /// <param name="matchIds">Whether a name may also be a user id.</param>
    /// <returns>The people found, with the name each was given by, and the names no user has.</returns>
    public static async Task<CohortPeopleMatch> FindAsync(UserManager<IUser> userManager, IEnumerable<string> names, bool matchIds = false)
    {
        ArgumentNullException.ThrowIfNull(userManager);

        var found = new List<CohortPerson>();
        var unknown = new List<string>();

        foreach (var name in names ?? [])
        {
            var user = (matchIds ? await userManager.FindByIdAsync(name) : null)
                ?? await userManager.FindByNameAsync(name)
                ?? (name.Contains('@') ? await userManager.FindByEmailAsync(name) : null);

            if (user is null)
            {
                unknown.Add(name);

                continue;
            }

            found.Add(new CohortPerson(name, await userManager.GetUserIdAsync(user), user));
        }

        return new CohortPeopleMatch(found, unknown);
    }
}

/// <summary>
/// A person named for a cohort.
/// </summary>
/// <param name="Given">The name the person was given by.</param>
/// <param name="UserId">The user id.</param>
/// <param name="User">The user.</param>
public sealed record CohortPerson(string Given, string UserId, IUser User);

/// <summary>
/// The people found for the names given, and the names no user has.
/// </summary>
/// <param name="Found">The people found.</param>
/// <param name="Unknown">The names no user has.</param>
public sealed record CohortPeopleMatch(IReadOnlyList<CohortPerson> Found, IReadOnlyList<string> Unknown);
