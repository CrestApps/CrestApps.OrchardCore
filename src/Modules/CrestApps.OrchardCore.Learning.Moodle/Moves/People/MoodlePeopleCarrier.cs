using CrestApps.Core;
using CrestApps.OrchardCore.ContentTransfer.Ledger;
using CrestApps.OrchardCore.Learning.Moodle.Core.Moves;
using CrestApps.OrchardCore.Learning.Moodle.Core.Records;
using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.Users;
using Microsoft.AspNetCore.Identity;
using OrchardCore.Users;
using OrchardCore.Users.Models;

namespace CrestApps.OrchardCore.Learning.Moodle.Moves.People;

/// <summary>
/// Carries the people: a user for everybody with an email of their own. Somebody who has a user here keeps it as it is,
/// with its roles and password, and gets the records.
/// </summary>
internal sealed class MoodlePeopleCarrier : IMoodleRecordCarrier
{
    private readonly MoodleUserDirectory _directory;
    private readonly MoodleUserWriter _writer;
    private readonly MoodlePasswords _passwords;
    private readonly UserManager<IUser> _users;

    /// <summary>
    /// Initializes a new instance of the <see cref="MoodlePeopleCarrier"/> class.
    /// </summary>
    /// <param name="directory">Finds the users here.</param>
    /// <param name="writer">Writes the users.</param>
    /// <param name="passwords">Carries the passwords.</param>
    /// <param name="users">The users.</param>
    public MoodlePeopleCarrier(
        MoodleUserDirectory directory,
        MoodleUserWriter writer,
        MoodlePasswords passwords,
        UserManager<IUser> users)
    {
        _directory = directory;
        _writer = writer;
        _passwords = passwords;
        _users = users;
    }

    /// <inheritdoc />
    public string Kind => MoodleTables.Users;

    /// <inheritdoc />
    public int Order => MoodleStageOrder.People;

    /// <inheritdoc />
    public async Task<IReadOnlyList<MoodleCarryPlan>> PlanAsync(MoodleCarryContext context, IReadOnlyList<MoodleRecord> records, CancellationToken cancellationToken = default)
    {
        var people = await MoodlePeople.GetAsync(context.Source);
        var persons = records.Select(record => people.Find(record.Id)).ToList();
        var firsts = persons.ToDictionary(person => person.Id, person => GetFirst(context, people, person), StringComparer.Ordinal);
        var entries = await context.FindAsync(Kind, persons.Select(person => person.Id).Concat(firsts.Values.Where(id => id is not null)), cancellationToken);
        var users = await _directory.FindByIdsAsync(entries.Values.Select(entry => entry.Target.Id), cancellationToken);
        var emails = await _directory.FindByEmailsAsync(persons.Where(person => person.IsUsable).Select(person => person.EmailKey), cancellationToken);
        var plans = new List<MoodleCarryPlan>();

        foreach (var (record, person) in records.Zip(persons))
        {
            var plan = new MoodleCarryPlan(record) { Label = person.FullName };

            plans.Add(plan);

            if (!IsBrought(context, people, person, plan))
            {
                continue;
            }

            if (firsts[person.Id] is { } first && first != person.Id)
            {
                // The same person as the first account with the email: the records of both go to one user.
                plan.State = first;
                plan.SourceHash = MoodleHash.Of(first);
                plan.Target = entries.GetValueOrDefault(first)?.Target ?? default;
                plan.Settle(ImportOutcome.Matched, MoodleReasons.SamePerson);

                continue;
            }

            await PlanAsync(context, people, person, plan, entries.GetValueOrDefault(person.Id), users, emails);
        }

        return plans;
    }

    /// <inheritdoc />
    public async Task CarryAsync(MoodleCarryContext context, IReadOnlyList<MoodleCarryPlan> plans, CancellationToken cancellationToken = default)
    {
        foreach (var plan in plans.Where(plan => plan.State is MoodleUserWork))
        {
            await WriteAsync(context, plan, (MoodleUserWork)plan.State, cancellationToken);
        }

        var carried = plans.Where(plan => plan.State is not string).ToDictionary(plan => plan.Record.Id, StringComparer.Ordinal);

        foreach (var plan in plans.Where(plan => plan.State is string && plan.Target.IsEmpty))
        {
            if (carried.GetValueOrDefault((string)plan.State) is { Target.IsEmpty: false } first)
            {
                plan.Target = first.Target;
            }
            else
            {
                plan.Skip(MoodleReasons.SamePersonNotBrought);
            }
        }
    }

    // The account whose user the records of a person go to: the first one with the email when they are one person.
    private static string GetFirst(MoodleCarryContext context, MoodlePeople people, MoodlePerson person)
        => person.IsUsable && people.Shared.TryGetValue(person.EmailKey, out var shared) && context.Answers.Is(MoodlePeople.GetSharedEmailQuestion(person.EmailKey), MoodlePeopleAnswers.Merge)
            ? shared[0].Id
            : null;

    private static bool IsBrought(MoodleCarryContext context, MoodlePeople people, MoodlePerson person, MoodleCarryPlan plan)
    {
        if (person.IsGuest)
        {
            plan.Skip(MoodleReasons.SystemAccount);

            return false;
        }

        if (person.IsDeleted)
        {
            plan.Skip(MoodleReasons.DeletedInMoodle);

            return false;
        }

        if (person.EmailKey is null)
        {
            plan.Skip(MoodleReasons.NoEmail);

            return false;
        }

        if (!people.Shared.ContainsKey(person.EmailKey))
        {
            return true;
        }

        switch (context.Answers.Get(MoodlePeople.GetSharedEmailQuestion(person.EmailKey)))
        {
            case MoodlePeopleAnswers.Merge:
                return true;
            case null:
                plan.Skip(MoodleReasons.Unanswered);

                return false;
            case var answer when answer == MoodlePeopleAnswers.OnlyPrefix + person.Id:
                return true;
            default:
                plan.Skip(MoodleReasons.SharedEmail);

                return false;
        }
    }

    private async Task PlanAsync(
        MoodleCarryContext context,
        MoodlePeople people,
        MoodlePerson person,
        MoodleCarryPlan plan,
        ImportLedgerEntry entry,
        IReadOnlyDictionary<string, User> users,
        ILookup<string, User> emails)
    {
        var values = await _writer.GetValuesAsync(context, people, person);
        var same = emails[_directory.NormalizeEmail(person.EmailKey)].ToList();

        plan.SourceHash = values.GetHash();

        if (entry is { Target.IsEmpty: false })
        {
            var user = users.GetValueOrDefault(entry.Target.Id);

            if (user is not null && !MoodleAccountMark.IsOn(user, context.Run.SourceSystem, person.Id))
            {
                // The user was here before Moodle's people came, so nothing of it is ever changed.
                plan.Target = entry.Target;
                plan.Settle(ImportOutcome.Unchanged);

                return;
            }

            plan.TargetVersion = user is null ? null : MoodleUserWriter.GetVersion(user);
            plan.Compare(entry, plan.TargetVersion);

            if (plan.Outcome == ImportOutcome.Unchanged && await _passwords.IsDueAsync(context, person, user))
            {
                // The ledger knows nothing of passwords, so a new one in Moodle is found by looking at the user.
                plan.Settle(ImportOutcome.Updated);
            }

            if (plan.Outcome == ImportOutcome.Updated && same.Any(other => other.UserId != user.UserId))
            {
                plan.Settle(ImportOutcome.Conflict, MoodleReasons.EmailTakenHere);
            }

            plan.State = plan.IsWrite ? new MoodleUserWork(person, values, user) : null;

            return;
        }

        if (same.FirstOrDefault(user => MoodleAccountMark.IsOn(user, context.Run.SourceSystem, person.Id)) is { } own)
        {
            // A batch that stopped after it made the user is done again.
            plan.Settle(ImportOutcome.Created);
            plan.State = new MoodleUserWork(person, values, own);

            return;
        }

        if (same.Count == 0)
        {
            plan.Settle(ImportOutcome.Created);
            plan.State = new MoodleUserWork(person, values, null);

            return;
        }

        Match(context, plan, same);
    }

    private static void Match(MoodleCarryContext context, MoodleCarryPlan plan, List<User> same)
    {
        if (same.Count > 1)
        {
            plan.Skip(MoodleReasons.SeveralHere);

            return;
        }

        var user = same[0];

        switch (context.Answers.Get(MoodlePeopleAnswers.Existing, MoodlePeopleAnswers.Confirmed))
        {
            case MoodlePeopleAnswers.Skip:
                plan.Skip(MoodleReasons.ExistsHere);

                return;
            case MoodlePeopleAnswers.Confirmed when !user.EmailConfirmed && !UserEmailOwnership.IsVerified(user.Properties, user.Email):
                // Whoever made that user may not be the person the records belong to.
                plan.Skip(MoodleReasons.ExistsHereUnconfirmed);

                return;
            default:
                plan.Target = new RecordRef(MoodleTargetKinds.User, user.UserId);
                plan.Settle(ImportOutcome.Matched);

                return;
        }
    }

    private async Task WriteAsync(MoodleCarryContext context, MoodleCarryPlan plan, MoodleUserWork work, CancellationToken cancellationToken)
    {
        var user = work.User;
        IdentityResult result;

        if (user is null)
        {
            var record = work.Person.Record;
            var wanted = context.Answers.Is(MoodlePeopleAnswers.UserName, MoodlePeopleAnswers.Email) || string.IsNullOrWhiteSpace(record.Get("username"))
                ? record.Get("email")
                : record.Get("username");

            // Without the password of Moodle the person sets one with the link to reset it, or signs in another way.
            user = new User
            {
                UserId = UniqueId.GenerateId().ToLowerInvariant(),
                UserName = await _directory.GetFreeUserNameAsync(wanted),
            };
            await _writer.ApplyAsync(user, work.Values, context, work.Person, cancellationToken);
            await _passwords.ApplyAsync(context, work.Person, user);
            result = await _users.CreateAsync(user);
        }
        else
        {
            await _writer.ApplyAsync(user, work.Values, context, work.Person, cancellationToken);
            await _passwords.ApplyAsync(context, work.Person, user);
            result = await _users.UpdateAsync(user);
        }

        if (!result.Succeeded)
        {
            // The codes say what is wrong without naming the person.
            plan.Fail(MoodleReasons.UserRefused, string.Join(", ", result.Errors.Select(error => error.Code)));

            return;
        }

        plan.Target = new RecordRef(MoodleTargetKinds.User, user.UserId);
        plan.TargetVersion = MoodleUserWriter.GetVersion(user);
    }
}
