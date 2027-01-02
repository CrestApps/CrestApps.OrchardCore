using CrestApps.OrchardCore.Learning.Moodle.Core.Moves;
using CrestApps.OrchardCore.Learning.Moodle.Core.Moves.Comparisons;
using CrestApps.OrchardCore.Learning.Moodle.Core.Records;
using CrestApps.OrchardCore.Learning.Moodle.Moves.People;
using CrestApps.OrchardCore.Users.Core.Models;
using OrchardCore.Entities;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Learning.Moodle.Moves.Comparisons;

/// <summary>
/// Compares the accounts of Moodle with the users here.
/// </summary>
internal sealed class MoodlePeopleChecker : MoodleRecordChecker
{
    private readonly MoodleUserDirectory _directory;

    public MoodlePeopleChecker(
        MoodleUserDirectory directory,
        IClock clock,
        ILocalClock localClock)
        : base(clock, localClock)
    {
        _directory = directory;
    }

    public override string Kind => MoodleTables.Users;

    public override int Order => MoodleStageOrder.People;

    protected override async Task CompareAsync(MoodleCarryContext context, IReadOnlyList<MoodleRecordCheck> checks, CancellationToken cancellationToken)
    {
        var users = await _directory.FindByIdsAsync(checks.Select(check => check.Target.Id), cancellationToken);

        foreach (var check in checks)
        {
            if (users.GetValueOrDefault(check.Target.Id) is not { } user)
            {
                check.Miss();

                continue;
            }

            check.Comparison.Text(MoodleComparedFields.Email, check.Record.Get("email"), user.Email, StringComparison.OrdinalIgnoreCase);

            // A user who was here before the move keeps their own name, as does the second account of one person.
            if (MoodleAccountMark.IsOn(user, context.Run.SourceSystem, check.Record.Id))
            {
                var name = user.TryGet<UserFullNamePart>(out var part) ? part : new UserFullNamePart();

                check.Comparison
                    .Text(MoodleComparedFields.FirstName, check.Record.Get("firstname"), name.FirstName)
                    .Text(MoodleComparedFields.LastName, check.Record.Get("lastname"), name.LastName)
                    .Flag(MoodleComparedFields.SignIn, !check.Record.GetFlag("suspended"), user.IsEnabled);
            }

            check.Settle();
        }
    }
}
