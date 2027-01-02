using CrestApps.OrchardCore.Learning.Moodle.Moves.People;
using CrestApps.OrchardCore.Users;
using CrestApps.OrchardCore.Users.Core.Models;
using CrestApps.OrchardCore.Users.LegacyPasswords;
using OrchardCore.Entities;
using OrchardCore.Users.Indexes;
using OrchardCore.Users.Models;
using YesSql;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.Learning.Moodle.Invitations;

/// <summary>
/// Finds the people who are invited, and says what each of them can sign in with.
/// </summary>
public sealed class MoodleInvitationPeople
{
    private readonly ISession _session;
    private readonly ILegacyPasswordService _passwords;

    /// <summary>
    /// Initializes a new instance of the <see cref="MoodleInvitationPeople"/> class.
    /// </summary>
    /// <param name="session">The session.</param>
    /// <param name="passwords">The passwords from another system, while their feature is on.</param>
    public MoodleInvitationPeople(ISession session, ILegacyPasswordService passwords = null)
    {
        _session = session;
        _passwords = passwords;
    }

    /// <summary>
    /// Finds a user.
    /// </summary>
    /// <param name="userId">The id.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The user, or <see langword="null"/>.</returns>
    public Task<User> FindAsync(string userId, CancellationToken cancellationToken)
        => _session.Query<User, UserIndex>(index => index.UserId == userId).FirstOrDefaultAsync(cancellationToken);

    /// <summary>
    /// Gets the next users of the site, in the order they were made.
    /// </summary>
    /// <param name="after">The document the last of them was in.</param>
    /// <param name="count">The most users to return.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The users.</returns>
    public async Task<IReadOnlyList<User>> PageAsync(long after, int count, CancellationToken cancellationToken)
        => [.. await _session.Query<User, UserIndex>(index => index.DocumentId > after)
            .OrderBy(index => index.DocumentId)
            .Take(count)
            .ListAsync(cancellationToken)];

    /// <summary>
    /// Keeps the mark of an invitation, or takes it away, and saves at once. It fails when somebody changed the user
    /// meanwhile.
    /// </summary>
    /// <param name="user">The user.</param>
    /// <param name="mark">The mark, or <see langword="null"/>.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    public async Task MarkAsync(User user, MoodleInvitationMark mark, CancellationToken cancellationToken)
    {
        if (mark is null)
        {
            user.Properties.Remove(nameof(MoodleInvitationMark));
        }
        else
        {
            user.Put(mark);
        }

        await _session.SaveAsync(user, checkConcurrency: true, cancellationToken: cancellationToken);
        await _session.SaveChangesAsync(cancellationToken);
    }

    /// <summary>
    /// Gets whether a wave goes to a user: a move made their account, it is not disabled, and they belong to the audience.
    /// </summary>
    /// <param name="user">The user.</param>
    /// <param name="settings">The settings of the wave.</param>
    /// <returns><see langword="true"/> when it does.</returns>
    public bool IsInvited(User user, MoodleInvitationSettings settings)
        => user.IsEnabled &&
            MoodleAccountMark.Find(user)?.Source == settings.SourceSystem &&
            (settings.Audience == MoodleInvitationAudience.NoPassword
                ? GetPassword(user) != MoodleInvitationPassword.Own
                : MoodleInvitationMark.Find(user) is null);

    /// <summary>
    /// Describes a user as the reader of an invitation.
    /// </summary>
    /// <param name="user">The user.</param>
    /// <param name="password">What to say about the password, or nothing for what the user has.</param>
    /// <returns>The reader.</returns>
    public MoodleInvitationReader Describe(User user, MoodleInvitationPassword? password = null)
        => new(
            user.TryGet<UserFullNamePart>(out var name) && !string.IsNullOrWhiteSpace(name.FirstName) ? name.FirstName : user.UserName,
            user.UserName,
            password ?? GetPassword(user));

    private MoodleInvitationPassword GetPassword(User user)
        => string.IsNullOrEmpty(user.PasswordHash) ? MoodleInvitationPassword.None
            : _passwords?.IsCarried(user.PasswordHash) == true ? MoodleInvitationPassword.Moodle
            : MoodleInvitationPassword.Own;
}
