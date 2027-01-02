using CrestApps.OrchardCore.ContentTransfer.Ledger;
using CrestApps.OrchardCore.Learning.Moodle.Core.Moves;
using CrestApps.OrchardCore.Learning.Moodle.Core.Records;
using CrestApps.OrchardCore.Learning.Moodle.Moves.Attempts;
using CrestApps.OrchardCore.Learning.Moodle.Moves.Learners;
using CrestApps.OrchardCore.Learning.Packages;
using CrestApps.OrchardCore.Learning.Packages.Core.Services;
using CrestApps.OrchardCore.Learning.Packages.Models;
using CrestApps.OrchardCore.Learning.Packages.Services;
using CrestApps.OrchardCore.Records;

namespace CrestApps.OrchardCore.Learning.Moodle.Moves.CoursePackages;

/// <summary>
/// Moves the attempts on packages, each person and package at once.
/// </summary>
internal sealed class MoodlePackageHistoryCarrier : MoodleActivityRecordCarrier
{
    private readonly MoodlePackageItems _items;
    private readonly PackageRuntimeStore _states;
    private readonly IPackageStateImporter _importer;

    /// <summary>
    /// Initializes a new instance of the <see cref="MoodlePackageHistoryCarrier"/> class.
    /// </summary>
    /// <param name="learners">The learners.</param>
    /// <param name="items">The packages.</param>
    /// <param name="states">The states.</param>
    /// <param name="importer">Writes past states.</param>
    public MoodlePackageHistoryCarrier(
        MoodleLearners learners,
        MoodlePackageItems items,
        PackageRuntimeStore states,
        IPackageStateImporter importer)
        : base(learners)
    {
        _items = items;
        _states = states;
        _importer = importer;
    }

    /// <inheritdoc />
    public override string Kind => MoodleLedgerKinds.PackageHistory;

    /// <inheritdoc />
    public override bool CanRead(IMoodleRecordSource source)
        => source.Tables.Contains(MoodleTables.PackageTracks);

    /// <inheritdoc />
    public override IAsyncEnumerable<MoodleRecord> ReadAsync(MoodleCarryContext context, CancellationToken cancellationToken = default)
        => MoodlePackageTracks.ReadAsync(context.Source, cancellationToken);

    /// <summary>
    /// Gets the version of a state, which changes when the person opens the package here.
    /// </summary>
    /// <param name="state">The state.</param>
    /// <returns>The version.</returns>
    public static string GetVersion(PackageRuntimeState state)
        => MoodleHash.Of($"{state.Sessions}", $"{state.Attempts}", $"{state.LastLaunchedUtc?.Ticks}", $"{state.LastCommitUtc?.Ticks}");

    /// <inheritdoc />
    protected override async Task SettleAsync(MoodleCarryContext context, IReadOnlyList<MoodleCarryPlan> plans, IReadOnlyDictionary<string, ImportLedgerEntry> entries, CancellationToken cancellationToken)
    {
        var packages = await MoodlePackageTracks.GetPackagesAsync(context.Source);

        foreach (var plan in plans)
        {
            var work = GetWork(plan);
            var package = packages.GetValueOrDefault(plan.Record.Get("coursemoduleid") ?? string.Empty);
            var part = await _items.FindAsync(work.ItemId) ?? (work.ItemId is null ? Predict(package) : null);

            if (part is null)
            {
                plan.Skip(MoodleReasons.ActivityNotBrought);

                continue;
            }

            var (state, continuation) = MoodlePackageStates.Build(plan.Record, package, part);

            work.Content = state;
            plan.SourceHash = MoodleHash.Of(plan.Record.Children.SelectMany(child => child.Values.OrderBy(value => value.Key, StringComparer.Ordinal).SelectMany(value => new[] { value.Key, value.Value })));

            var entry = entries.GetValueOrDefault(plan.Record.Id);
            var existing = entry?.Target.Id is { Length: > 0 } id
                ? await _states.FindByIdAsync(id, cancellationToken)
                : await _states.FindAsync(work.Learner?.Enrollment?.ItemId, work.ItemId, cancellationToken);

            if (entry is null && existing is not null)
            {
                plan.Target = new RecordRef(MoodleTargetKinds.PackageState, existing.ItemId);
                plan.Settle(ImportOutcome.Conflict, MoodleReasons.StartedHere);

                continue;
            }

            plan.Compare(entry, existing is null ? null : GetVersion(existing));

            if (plan.IsWrite && continuation == MoodlePackageContinuation.BeginsAnew)
            {
                plan.Reason = new ImportReason(MoodleReasons.BeginsAnew);
            }
        }
    }

    /// <inheritdoc />
    protected override async Task<int> CarryAsync(MoodleCarryContext context, MoodleCarryPlan plan, MoodleActivityWork work, CancellationToken cancellationToken)
    {
        var state = (PackageRuntimeState)work.Content;

        state.ItemId = plan.Outcome == ImportOutcome.Updated ? plan.Target.Id : null;
        state.EnrollmentId = work.Learner.Enrollment.ItemId;
        state.UserId = work.Learner.Enrollment.UserId;
        state.CourseId = work.Learner.Enrollment.CourseId;
        state.PackageItemId = work.ItemId;
        state.ImportedFrom = MoodleConstants.Importer;

        var result = await _importer.ImportAsync(state, cancellationToken);

        if (result.Error != PackageStateImportError.None)
        {
            throw new InvalidOperationException($"The history of a package was refused: {result.Error} {result.InvalidValue}");
        }

        plan.Target = new RecordRef(MoodleTargetKinds.PackageState, result.State.ItemId);
        plan.TargetVersion = GetVersion(result.State);

        return state.Attempts;
    }

    // In a dry run the package isn't here yet. It will be the one in Moodle.
    private static LearningPackagePart Predict(MoodleRecord package)
    {
        var launched = package?.Children.FirstOrDefault(sco => sco.Id == package.Get("launch"));

        return new LearningPackagePart
        {
            Standard = package?.Get("version")?.Contains("1.3", StringComparison.Ordinal) == true ? PackagesConstants.Standards.Scorm2004FourthEdition : PackagesConstants.Standards.Scorm12,
            ManifestIdentifier = launched?.Get("manifest"),
            LaunchItemIdentifier = launched?.Get("identifier"),
        };
    }
}
