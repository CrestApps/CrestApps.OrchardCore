using System.Globalization;
using CrestApps.OrchardCore.Learning.Moodle.Core.Moves;
using CrestApps.OrchardCore.Learning.Moodle.Core.Moves.Comparisons;
using CrestApps.OrchardCore.Learning.Moodle.Core.Records;
using CrestApps.OrchardCore.Learning.Moodle.Moves.CoursePackages;
using CrestApps.OrchardCore.Learning.Packages.Core.Services;
using CrestApps.OrchardCore.Learning.Packages.Models;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Learning.Moodle.Moves.Comparisons;

/// <summary>
/// Compares the attempts on packages: how many there are, and the score and the result of each.
/// </summary>
internal sealed class MoodlePackageHistoryChecker : MoodleRecordChecker
{
    private readonly MoodlePackageItems _items;
    private readonly PackageRuntimeStore _states;

    /// <summary>
    /// Initializes a new instance of the <see cref="MoodlePackageHistoryChecker"/> class.
    /// </summary>
    /// <param name="items">The packages.</param>
    /// <param name="states">The states.</param>
    /// <param name="clock">The clock.</param>
    /// <param name="localClock">The clock of the site.</param>
    public MoodlePackageHistoryChecker(
        MoodlePackageItems items,
        PackageRuntimeStore states,
        IClock clock,
        ILocalClock localClock)
        : base(clock, localClock)
    {
        _items = items;
        _states = states;
    }

    /// <inheritdoc />
    public override string Kind => MoodleLedgerKinds.PackageHistory;

    /// <inheritdoc />
    public override int Order => MoodleStageOrder.Attempts;

    /// <inheritdoc />
    public override bool CanRead(IMoodleRecordSource source)
        => source.Tables.Contains(MoodleTables.PackageTracks);

    /// <inheritdoc />
    public override IAsyncEnumerable<MoodleRecord> ReadAsync(MoodleCarryContext context, CancellationToken cancellationToken = default)
        => MoodlePackageTracks.ReadAsync(context.Source, cancellationToken);

    /// <inheritdoc />
    protected override async Task CompareAsync(MoodleCarryContext context, IReadOnlyList<MoodleRecordCheck> checks, CancellationToken cancellationToken)
    {
        var packages = await MoodlePackageTracks.GetPackagesAsync(context.Source);

        foreach (var check in checks)
        {
            var state = await _states.FindByIdAsync(check.Target.Id, cancellationToken);

            if (state is null || await _items.FindAsync(state.PackageItemId) is not { } part)
            {
                check.Miss();

                continue;
            }

            var (moodle, _) = MoodlePackageStates.Build(check.Record, packages.GetValueOrDefault(check.Record.Get("coursemoduleid") ?? string.Empty), part);

            check.Comparison.Text(MoodleComparedFields.Attempts, moodle.Attempts.ToString(CultureInfo.InvariantCulture), state.Attempts.ToString(CultureInfo.InvariantCulture));
            check.Comparison.Text(MoodleComparedFields.Score, GetScores(moodle), GetScores(state));
            check.Comparison.Text(MoodleComparedFields.State, GetState(moodle), GetState(state));
            check.Comparison.Date(MoodleComparedFields.LastActive, moodle.LastCommitUtc, state.LastCommitUtc);
            check.Settle();
        }
    }

    private static string GetScores(PackageRuntimeState state)
        => string.Join("; ", state.AttemptScores.OrderBy(attempt => attempt.Number).Select(attempt => attempt.Score?.ToString("0.##", CultureInfo.InvariantCulture) ?? "-"));

    // Of the last attempt, as the person goes on with it or not.
    private static string GetState(PackageRuntimeState state)
        => state.AttemptScores.MaxBy(attempt => attempt.Number) is { } last && (last.Completed || last.Passed is not null) ? MoodleComparedValues.Completed : MoodleComparedValues.NotFinished;
}
