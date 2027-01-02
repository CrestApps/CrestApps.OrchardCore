using CrestApps.OrchardCore.Learning.Moodle.Core.Moves;
using CrestApps.OrchardCore.Users.LegacyPasswords;
using OrchardCore.Users.Models;

namespace CrestApps.OrchardCore.Learning.Moodle.Moves.People;

/// <summary>
/// Carries the passwords of Moodle, when a person chose so: each user keeps the hash until their first sign-in.
/// </summary>
internal sealed class MoodlePasswords
{
    private readonly IMoodleSourceStore _sources;
    private readonly MoodlePeppers _peppers;
    private readonly ILegacyPasswordService _passwords;

    private IReadOnlyList<string> _known;

    /// <summary>
    /// Initializes a new instance of the <see cref="MoodlePasswords"/> class.
    /// </summary>
    /// <param name="sources">The moves.</param>
    /// <param name="peppers">The peppers of the Moodle site.</param>
    /// <param name="passwords">Keeps passwords of other systems, when that feature is on.</param>
    public MoodlePasswords(
        IMoodleSourceStore sources,
        MoodlePeppers peppers,
        ILegacyPasswordService passwords = null)
    {
        _sources = sources;
        _peppers = peppers;
        _passwords = passwords;
    }

    /// <summary>
    /// Gets whether the site can keep passwords of Moodle.
    /// </summary>
    public bool IsAvailable => _passwords is not null;

    /// <summary>
    /// Gets whether a person signs in to Moodle with a password that can be checked here.
    /// </summary>
    /// <param name="person">The person.</param>
    /// <returns><see langword="true"/> when the password can come along.</returns>
    public bool CanCarry(MoodlePerson person)
        => person.HasMoodlePassword && _passwords?.CanCarry(person.Record.Get("password")) == true;

    /// <summary>
    /// Gets whether the user should get the password of Moodle now. Somebody who has a password of this site keeps it.
    /// </summary>
    /// <param name="context">The run.</param>
    /// <param name="person">The person.</param>
    /// <param name="user">The user, or <see langword="null"/> for a new one.</param>
    /// <returns><see langword="true"/> when <see cref="ApplyAsync"/> has something to write.</returns>
    public async Task<bool> IsDueAsync(MoodleCarryContext context, MoodlePerson person, User user)
    {
        if (!context.Answers.Is(MoodlePeopleAnswers.Password, MoodlePeopleAnswers.Keep) || !CanCarry(person))
        {
            return false;
        }

        if (user is null || string.IsNullOrEmpty(user.PasswordHash))
        {
            return true;
        }

        return _passwords.IsCarried(user.PasswordHash) &&
            !_passwords.Keeps(user.UserId, user.PasswordHash, person.Record.Get("password"), await GetPeppersAsync(context));
    }

    /// <summary>
    /// Gives the user the password of Moodle when it is due. The caller saves the user.
    /// </summary>
    /// <param name="context">The run.</param>
    /// <param name="person">The person.</param>
    /// <param name="user">The user, with its id.</param>
    /// <returns>A task that completes when it is done.</returns>
    public async Task ApplyAsync(MoodleCarryContext context, MoodlePerson person, User user)
    {
        if (await IsDueAsync(context, person, user))
        {
            user.PasswordHash = _passwords.Carry(user.UserId, person.Record.Get("password"), await GetPeppersAsync(context));
        }
    }

    private async Task<IReadOnlyList<string>> GetPeppersAsync(MoodleCarryContext context)
        => _known ??= context.SourceId is null ? [] : _peppers.Read(await _sources.FindByIdAsync(context.SourceId));
}
