using System.Globalization;
using CrestApps.OrchardCore.ContentTransfer.Ledger;
using CrestApps.OrchardCore.Learning.Moodle.Core.Moves;
using CrestApps.OrchardCore.Learning.Moodle.Core.Records;
using CrestApps.OrchardCore.Learning.Programs;
using CrestApps.OrchardCore.Learning.Programs.Models;
using CrestApps.OrchardCore.Learning.Programs.Services;
using CrestApps.OrchardCore.Records;

namespace CrestApps.OrchardCore.Learning.Moodle.Moves.Competencies;

/// <summary>
/// Moves how far people are on their learning plans. A plan that is complete in Moodle is a completed path with its date.
/// </summary>
internal sealed class MoodlePlanCarrier : IMoodleRecordCarrier
{
    private readonly IEnumerable<ILearningPathImporter> _importers;
    private readonly IEnumerable<ILearningPathService> _paths;

    /// <summary>
    /// Initializes a new instance of the <see cref="MoodlePlanCarrier"/> class.
    /// </summary>
    /// <param name="importers">Writes progress. There is none while the feature is off.</param>
    /// <param name="paths">Finds progress.</param>
    public MoodlePlanCarrier(
        IEnumerable<ILearningPathImporter> importers,
        IEnumerable<ILearningPathService> paths)
    {
        _importers = importers;
        _paths = paths;
    }

    /// <inheritdoc />
    public string Kind => MoodleTables.Plans;

    /// <inheritdoc />
    public int Order => MoodleStageOrder.LearningPlans;

    /// <inheritdoc />
    public int BatchSize => 50;

    /// <inheritdoc />
    public async Task<IReadOnlyList<MoodleCarryPlan>> PlanAsync(MoodleCarryContext context, IReadOnlyList<MoodleRecord> records, CancellationToken cancellationToken = default)
    {
        var entries = await context.FindAsync(Kind, records.Select(record => record.Id), cancellationToken);
        var templates = await context.FindAsync(MoodleTables.PlanTemplates, records.Select(MoodlePlanState.GetTemplateId), cancellationToken);
        var people = await context.FindTargetsAsync(MoodleTables.Users, records.Select(record => record.Get("userid")), cancellationToken);
        var plans = new List<MoodleCarryPlan>();

        foreach (var record in records)
        {
            var template = templates.GetValueOrDefault(MoodlePlanState.GetTemplateId(record) ?? string.Empty);
            var plan = new MoodleCarryPlan(record) { Label = record.Get("name") };

            plans.Add(plan);

            if (!_importers.Any())
            {
                plan.Skip(MoodleReasons.FeatureOff, ProgramsConstants.Features.Paths);
            }
            else if (!context.Answers.Is(MoodleCompetencyAnswers.Plans, MoodleCompetencyAnswers.Bring))
            {
                plan.Skip(MoodleReasons.ChosenNot);
            }
            else if (MoodlePlanState.GetTemplateId(record) is null)
            {
                plan.Skip(MoodleReasons.PlanOfOnePerson);
            }
            else if (MoodlePlanState.Get(record) is not { } state)
            {
                plan.Skip(MoodleReasons.PlanNotStarted);
            }
            else if (template is null || !template.Outcome.IsCarried())
            {
                // A plan nobody can follow here is listed with the person who had it.
                plan.Skip(template?.Reason?.Code ?? MoodleReasons.ParentNotBrought, [.. template?.Reason?.Values ?? []]);
            }
            else if (MoodleCarryContext.HasParent(plan, people, record.Get("userid"), MoodleReasons.PersonNotBrought, out var person))
            {
                var progress = new LearningPathProgress
                {
                    PathId = template.Target.Id,
                    UserId = person.Id,
                    State = state,
                    Source = context.Run.SourceSystem,
                    SourceId = record.Id,
                    StartedUtc = record.GetTimeUtc("timecreated") ?? default,
                    DueUtc = record.GetTimeUtc("duedate"),
                    CompletedUtc = state == LearningPathState.Completed ? record.GetTimeUtc("timemodified") : null,
                };

                plan.State = progress;
                plan.SourceHash = GetVersion(progress);
                await PlanAsync(plan, entries.GetValueOrDefault(record.Id), progress, cancellationToken);
            }
        }

        return plans;
    }

    /// <inheritdoc />
    public async Task CarryAsync(MoodleCarryContext context, IReadOnlyList<MoodleCarryPlan> plans, CancellationToken cancellationToken = default)
    {
        foreach (var plan in plans.Where(plan => plan.IsWrite))
        {
            if (await _importers.First().ImportAsync((LearningPathProgress)plan.State, cancellationToken) is not { } progress)
            {
                plan.Skip(MoodleReasons.ParentNotBrought);

                continue;
            }

            plan.Target = new RecordRef(MoodleTargetKinds.PathProgress, progress.ItemId);
            plan.TargetVersion = GetVersion(progress);
        }
    }

    // What the person completes here changes the courses of their progress, not the plan.
    private static string GetVersion(LearningPathProgress progress)
        => MoodleHash.Of(progress.PathId, progress.UserId, progress.State.ToString(), Format(progress.StartedUtc), Format(progress.DueUtc), Format(progress.CompletedUtc));

    private static string Format(DateTime? time)
        => time?.ToString("s", CultureInfo.InvariantCulture);

    private async Task PlanAsync(MoodleCarryPlan plan, ImportLedgerEntry entry, LearningPathProgress progress, CancellationToken cancellationToken)
    {
        var existing = string.IsNullOrEmpty(progress.PathId) || string.IsNullOrEmpty(progress.UserId) ? null : await _paths.First().FindProgressAsync(progress.PathId, progress.UserId, cancellationToken);

        if (entry is { Target.IsEmpty: false } && entry.Target.Id == (existing?.ItemId ?? entry.Target.Id))
        {
            plan.TargetVersion = existing is null ? null : GetVersion(existing);
            plan.Compare(entry, plan.TargetVersion);
        }
        else if (existing is not null)
        {
            plan.Target = new RecordRef(MoodleTargetKinds.PathProgress, existing.ItemId);
            plan.Settle(ImportOutcome.Conflict, MoodleReasons.PathStartedHere);
        }
        else
        {
            plan.Settle(ImportOutcome.Created);
        }
    }
}
