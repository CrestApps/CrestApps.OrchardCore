using System.Text.Json.Serialization;
using CrestApps.OrchardCore.Learning.Moodle.Core.Moves;
using CrestApps.OrchardCore.Learning.Moodle.Core.Records;
using CrestApps.OrchardCore.Users;
using Microsoft.Extensions.Localization;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.Learning.Moodle.Moves.People;

/// <summary>
/// Asks who the people of Moodle are here: what to do with those who have a user, and with accounts that share an email.
/// </summary>
internal sealed class MoodlePeopleSection : IMoodleMappingSection
{
    private readonly MoodleUserDirectory _directory;
    private readonly MoodlePasswords _passwords;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="MoodlePeopleSection"/> class.
    /// </summary>
    /// <param name="directory">Finds the users here.</param>
    /// <param name="passwords">Carries the passwords.</param>
    /// <param name="stringLocalizer">The localizer.</param>
    public MoodlePeopleSection(
        MoodleUserDirectory directory,
        MoodlePasswords passwords,
        IStringLocalizer<MoodlePeopleSection> stringLocalizer)
    {
        _directory = directory;
        _passwords = passwords;
        S = stringLocalizer;
    }

    /// <inheritdoc />
    public string Name => "people";

    /// <inheritdoc />
    [JsonIgnore]
    public LocalizationSource Title => LocalizationSource.Create<MoodlePeopleSection>("People");

    /// <inheritdoc />
    public LocalizedString Description
        => S["Everybody gets a user here with their name, email, language and time zone. Nobody is told until you tell them. A course backup does not say who was suspended, so look at those people afterwards."];

    /// <inheritdoc />
    public int Order => 100;

    /// <inheritdoc />
    public async Task<IReadOnlyList<MoodleMappingQuestion>> GetQuestionsAsync(IMoodleRecordSource source, CancellationToken cancellationToken = default)
    {
        var people = await MoodlePeople.GetAsync(source);
        var usable = people.All.Where(person => person.IsUsable).ToList();

        if (usable.Count == 0)
        {
            return [];
        }

        var questions = new List<MoodleMappingQuestion>();
        var here = await _directory.FindByEmailsAsync(usable.Select(person => person.EmailKey), cancellationToken);
        var known = here.SelectMany(users => users).Where(user => MoodleAccountMark.Find(user) is null).ToList();

        if (known.Count > 0)
        {
            var unconfirmed = known.Count(user => !user.EmailConfirmed && !UserEmailOwnership.IsVerified(user.Properties, user.Email));

            questions.Add(new MoodleMappingQuestion(MoodlePeopleAnswers.Existing, S["People who have a user here"])
            {
                Detail = unconfirmed == 0
                    ? S["Their user keeps its name, roles and password. It only gets the learning records."]
                    : S["Their user keeps its name, roles and password. It only gets the learning records. {0} of these users never confirmed their email, so they may be somebody else.", unconfirmed],
                Count = known.Count,
                Options =
                [
                    new MoodleMappingOption(MoodlePeopleAnswers.Confirmed, S["Match those who confirmed their email"]),
                    new MoodleMappingOption(MoodlePeopleAnswers.Match, S["Match all of them"]),
                    new MoodleMappingOption(MoodlePeopleAnswers.Skip, S["Leave them out"]),
                ],
                Suggestion = MoodlePeopleAnswers.Confirmed,
            });
        }

        questions.Add(new MoodleMappingQuestion(MoodlePeopleAnswers.UserName, S["User names of new users"])
        {
            Detail = S["A name somebody else has gets a number."],
            Count = usable.Count,
            Options =
            [
                new MoodleMappingOption(MoodlePeopleAnswers.MoodleName, S["The same as in Moodle"]),
                new MoodleMappingOption(MoodlePeopleAnswers.Email, S["The email"]),
            ],
            Suggestion = MoodlePeopleAnswers.MoodleName,
        });

        var withPassword = usable.Count(_passwords.CanCarry);

        if (withPassword > 0)
        {
            questions.Add(new MoodleMappingQuestion(MoodlePeopleAnswers.Password, S["Passwords"])
            {
                Detail = withPassword == usable.Count
                    ? S["Moodle's passwords can't be read by anybody, but they can be checked here at the first sign-in. That replaces them, and those nobody used are deleted after some time."]
                    : S["Moodle's passwords can't be read by anybody, but they can be checked here at the first sign-in. That replaces them, and those nobody used are deleted after some time. The other {0} people sign in to Moodle another way or have a password this site can't check, so they set a new one.", usable.Count - withPassword],
                Count = withPassword,
                Options =
                [
                    new MoodleMappingOption(MoodlePeopleAnswers.None, S["Leave them in Moodle: everybody sets a new password"]),
                    new MoodleMappingOption(MoodlePeopleAnswers.Keep, S["People keep the password they have in Moodle"]),
                ],
                Suggestion = MoodlePeopleAnswers.None,
            });
        }

        foreach (var (email, accounts) in people.Shared.OrderBy(pair => pair.Key, StringComparer.Ordinal))
        {
            questions.Add(new MoodleMappingQuestion(MoodlePeople.GetSharedEmailQuestion(email), S["Accounts with the email {0}", email])
            {
                Detail = S["A user here has an email of its own. When these are different people, give them their own email in Moodle and make the backups again."],
                Count = accounts.Count,
                Options =
                [
                    new MoodleMappingOption(MoodlePeopleAnswers.Merge, S["They are one person: bring one user with the records of all"]),
                    .. accounts.Select(account => new MoodleMappingOption(MoodlePeopleAnswers.OnlyPrefix + account.Id, S["Bring only {0} ({1})", account.FullName, account.Record.Get("username")])),
                    new MoodleMappingOption(MoodlePeopleAnswers.None, S["Bring none of them"]),
                ],
            });
        }

        return questions;
    }
}
