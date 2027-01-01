using Microsoft.AspNetCore.Identity;
using OrchardCore.Users;
using OrchardCore.Users.Indexes;
using OrchardCore.Users.Models;
using YesSql;
using YesSql.Services;

namespace CrestApps.OrchardCore.Learning.Moodle.Moves.People;

/// <summary>
/// Finds the users here, many at once.
/// </summary>
internal sealed class MoodleUserDirectory
{
    private const int BatchSize = 200;

    private readonly ISession _session;
    private readonly UserManager<IUser> _users;

    /// <summary>
    /// Initializes a new instance of the <see cref="MoodleUserDirectory"/> class.
    /// </summary>
    /// <param name="session">The session.</param>
    /// <param name="users">The users.</param>
    public MoodleUserDirectory(ISession session, UserManager<IUser> users)
    {
        _session = session;
        _users = users;
    }

    /// <summary>
    /// Finds users by their ids.
    /// </summary>
    /// <param name="ids">The ids.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The users that exist, by id.</returns>
    public async Task<IReadOnlyDictionary<string, User>> FindByIdsAsync(IEnumerable<string> ids, CancellationToken cancellationToken)
    {
        var found = new Dictionary<string, User>(StringComparer.Ordinal);

        foreach (var batch in ids.Where(id => !string.IsNullOrEmpty(id)).Distinct(StringComparer.Ordinal).Chunk(BatchSize))
        {
            foreach (var user in await _session.Query<User, UserIndex>(index => index.UserId.IsIn(batch)).ListAsync(cancellationToken))
            {
                found[user.UserId] = user;
            }
        }

        return found;
    }

    /// <summary>
    /// Finds users by their emails.
    /// </summary>
    /// <param name="emails">The emails.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The users, by email as <see cref="NormalizeEmail"/> gives it. An email may have several.</returns>
    public async Task<ILookup<string, User>> FindByEmailsAsync(IEnumerable<string> emails, CancellationToken cancellationToken)
    {
        var found = new List<User>();

        foreach (var batch in emails.Select(NormalizeEmail).Distinct(StringComparer.Ordinal).Chunk(BatchSize))
        {
            found.AddRange(await _session.Query<User, UserIndex>(index => index.NormalizedEmail.IsIn(batch)).ListAsync(cancellationToken));
        }

        return found.ToLookup(user => user.NormalizedEmail, StringComparer.Ordinal);
    }

    /// <summary>
    /// Gets an email the way users are found by it.
    /// </summary>
    /// <param name="email">The email.</param>
    /// <returns>The normalized email.</returns>
    public string NormalizeEmail(string email)
        => _users.NormalizeEmail(email);

    /// <summary>
    /// Makes a user name of a wanted one that is allowed and that nobody has.
    /// </summary>
    /// <param name="wanted">The wanted name.</param>
    /// <returns>The name, with a number when somebody else has the wanted one.</returns>
    public async Task<string> GetFreeUserNameAsync(string wanted)
    {
        var allowed = _users.Options.User.AllowedUserNameCharacters;
        var name = string.IsNullOrEmpty(allowed)
            ? wanted.Trim()
            : new string([.. wanted.Trim().Select(character => allowed.Contains(character, StringComparison.Ordinal) ? character : '-')]);

        for (var number = 1; ; number++)
        {
            var candidate = number == 1 ? name : $"{name}-{number}";

            if (await _users.FindByNameAsync(candidate) is null)
            {
                return candidate;
            }
        }
    }
}
