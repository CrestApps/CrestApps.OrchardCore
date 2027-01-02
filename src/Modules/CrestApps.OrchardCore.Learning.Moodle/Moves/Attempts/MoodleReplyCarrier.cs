using System.Globalization;
using CrestApps.OrchardCore.ContentTransfer.Ledger;
using CrestApps.OrchardCore.Learning.Core.Surveys;
using CrestApps.OrchardCore.Learning.Moodle.Core;
using CrestApps.OrchardCore.Learning.Moodle.Core.Moves;
using CrestApps.OrchardCore.Learning.Moodle.Core.Records;
using CrestApps.OrchardCore.Learning.Moodle.Moves.Courses;
using CrestApps.OrchardCore.Learning.Moodle.Moves.Learners;
using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.Surveys.Core.Access;
using CrestApps.OrchardCore.Surveys.Models;

namespace CrestApps.OrchardCore.Learning.Moodle.Moves.Attempts;

/// <summary>
/// Moves the replies to feedbacks and choices. Those with a name belong to the enrollment of the person. The anonymous
/// ones of an activity are written together, and the ledger only says how many there are.
/// </summary>
internal abstract class MoodleReplyCarrier : MoodleActivityRecordCarrier
{
    private readonly MoodleSurveyItems _items;
    private readonly MoodleResponses _responses;

    /// <summary>
    /// Initializes a new instance of the <see cref="MoodleReplyCarrier"/> class.
    /// </summary>
    /// <param name="learners">The learners.</param>
    /// <param name="items">The surveys.</param>
    /// <param name="responses">The responses.</param>
    protected MoodleReplyCarrier(
        MoodleLearners learners,
        MoodleSurveyItems items,
        MoodleResponses responses)
        : base(learners)
    {
        _items = items;
        _responses = responses;
    }

    /// <inheritdoc />
    public override IAsyncEnumerable<MoodleRecord> ReadAsync(MoodleCarryContext context, CancellationToken cancellationToken = default)
        => MoodleSurveyReplies.ReadAsync(context.Source, Kind, cancellationToken);

    /// <inheritdoc />
    public override async Task<IReadOnlyList<MoodleCarryPlan>> PlanAsync(MoodleCarryContext context, IReadOnlyList<MoodleRecord> records, CancellationToken cancellationToken = default)
    {
        var named = await base.PlanAsync(context, [.. records.Where(record => !MoodleSurveyReplies.IsAnonymous(record))], cancellationToken);
        var anonymous = await PlanAnonymousAsync(context, [.. records.Where(MoodleSurveyReplies.IsAnonymous)], cancellationToken);
        var plans = named.Concat(anonymous).ToDictionary(plan => plan.Record);

        return [.. records.Select(record => plans[record])];
    }

    /// <inheritdoc />
    public override async Task CarryAsync(MoodleCarryContext context, IReadOnlyList<MoodleCarryPlan> plans, CancellationToken cancellationToken = default)
    {
        foreach (var activity in plans.Where(plan => MoodleSurveyReplies.IsAnonymous(plan.Record) && plan.IsWrite).GroupBy(plan => plan.Record.Get("coursemoduleid"), StringComparer.Ordinal))
        {
            await CarryAnonymousAsync(context, [.. activity], cancellationToken);
        }

        await base.CarryAsync(context, [.. plans.Where(plan => !MoodleSurveyReplies.IsAnonymous(plan.Record))], cancellationToken);
    }

    /// <inheritdoc />
    protected override async Task SettleAsync(MoodleCarryContext context, IReadOnlyList<MoodleCarryPlan> plans, IReadOnlyDictionary<string, ImportLedgerEntry> entries, CancellationToken cancellationToken)
    {
        var versions = await _responses.GetVersionsAsync(plans.Select(plan => entries.GetValueOrDefault(plan.Record.Id)?.Target.Id), cancellationToken);

        foreach (var plan in plans)
        {
            var work = GetWork(plan);

            if (work.ItemId is not null && await _items.FindAsync(work.ItemId, cancellationToken) is null)
            {
                plan.Skip(MoodleReasons.NoQuestions);
            }
            else
            {
                var entry = entries.GetValueOrDefault(plan.Record.Id);

                plan.SourceHash = MoodleHash.Of(plan.Record.Values
                    .Where(value => value.Key == "timemodified" || value.Key.StartsWith(MoodleSurveyReplies.Answer, StringComparison.Ordinal))
                    .OrderBy(value => value.Key, StringComparer.Ordinal)
                    .SelectMany(value => new[] { value.Key, value.Value }));
                plan.Compare(entry, entry is null ? null : versions.GetValueOrDefault(entry.Target.Id ?? string.Empty));
            }

            AddOtherRows(plan);
        }
    }

    /// <inheritdoc />
    protected override async Task<int> CarryAsync(MoodleCarryContext context, MoodleCarryPlan plan, MoodleActivityWork work, CancellationToken cancellationToken)
    {
        var item = await _items.FindAsync(work.ItemId, cancellationToken);
        var survey = await ReadSurveyAsync(context, plan, cancellationToken);

        if (survey is null || !await _items.PublishAsync(item, context.Run.UserId, withChanges: false, cancellationToken))
        {
            plan.Target = default;
            plan.Skip(MoodleReasons.NoQuestions);
            AddOtherRows(plan);

            return 0;
        }

        var response = ToResponse(plan.Record, survey, item.Version.Definition, out var isText);

        response.ItemId = plan.Outcome == ImportOutcome.Updated ? plan.Target.Id : null;

        var saved = await _responses.SaveAsync(item, response, work.Learner, cancellationToken);

        plan.Target = new RecordRef(MoodleTargetKinds.SurveyResponse, saved.ItemId);
        plan.TargetVersion = MoodleResponses.GetVersion(saved);
        plan.Reason = isText ? new ImportReason(MoodleReasons.AnswersAsText) : null;
        AddOtherRows(plan);

        return 1;
    }

    private async Task<List<MoodleCarryPlan>> PlanAnonymousAsync(MoodleCarryContext context, IReadOnlyList<MoodleRecord> records, CancellationToken cancellationToken)
    {
        var plans = new List<MoodleCarryPlan>();

        if (records.Count == 0)
        {
            return plans;
        }

        var activities = await MoodleActivities.GetAsync(context.Source);
        var entries = await context.FindAsync(Kind, records.Select(record => record.Id).Concat(records.Select(MoodleSurveyReplies.GetFirstId)), cancellationToken);
        var items = await context.FindTargetsAsync(MoodleTables.CourseModules, records.Select(record => record.Get("coursemoduleid")), cancellationToken);
        var firsts = new Dictionary<string, MoodleCarryPlan>(StringComparer.Ordinal);

        foreach (var record in records)
        {
            var activity = activities.GetValueOrDefault(record.Get("coursemoduleid") ?? string.Empty);
            var plan = new MoodleCarryPlan(record) { GroupId = activity?.CourseId, Label = activity?.Name };

            plans.Add(plan);

            if (!MoodleCarryContext.HasParent(plan, items, record.Get("coursemoduleid"), MoodleReasons.ActivityNotBrought, out var item))
            {
                continue;
            }

            plan.State = new MoodleActivityWork(item.Id, Learner: null);
            plan.SourceHash = record.Get(MoodleSurveyReplies.Hash);

            var firstId = MoodleSurveyReplies.GetFirstId(record);

            if (record.Id == firstId)
            {
                firsts[firstId] = plan;
                await SettleFirstAsync(plan, item.Id, entries.GetValueOrDefault(record.Id), cancellationToken);
            }
            else if (firsts.TryGetValue(firstId, out var first))
            {
                Follow(plan, entries.GetValueOrDefault(record.Id), first.Outcome, first.Reason);
            }
            else
            {
                // The first came in an earlier batch and is done. It says how it went for all of them.
                var done = entries.GetValueOrDefault(firstId);

                Follow(plan, entries.GetValueOrDefault(record.Id), done?.Outcome ?? ImportOutcome.Created, done?.Reason);
                plan.Target = done?.Target ?? default;
                plan.TargetVersion = record.Get(MoodleSurveyReplies.Count);
            }
        }

        return plans;
    }

    private async Task SettleFirstAsync(MoodleCarryPlan plan, string itemId, ImportLedgerEntry entry, CancellationToken cancellationToken)
    {
        var item = await _items.FindAsync(itemId, cancellationToken);

        if (itemId is not null && item is null)
        {
            plan.Skip(MoodleReasons.NoQuestions);

            return;
        }

        // Somebody who took answers out here changed the survey, so they don't come back.
        plan.Compare(entry, entry is null || item is null ? null : (await _responses.ListAnonymousAsync(item.Survey.ItemId, cancellationToken)).Count.ToString(CultureInfo.InvariantCulture));

        if (plan.IsWrite)
        {
            plan.Reason = new ImportReason(MoodleReasons.Anonymous);
        }
    }

    private static void Follow(MoodleCarryPlan plan, ImportLedgerEntry entry, ImportOutcome outcome, ImportReason reason)
    {
        plan.Target = entry?.Target ?? default;
        plan.Outcome = outcome switch
        {
            ImportOutcome.Created or ImportOutcome.Updated => entry is null || entry.Target.IsEmpty ? ImportOutcome.Created : ImportOutcome.Updated,
            ImportOutcome.Unchanged when entry is null || entry.Target.IsEmpty => ImportOutcome.Created,
            _ => outcome,
        };
        plan.Reason = reason;
    }

    // All anonymous replies of the activity are written anew when one of them changed or came in addition, because
    // nothing says which one is which.
    private async Task CarryAnonymousAsync(MoodleCarryContext context, IReadOnlyList<MoodleCarryPlan> plans, CancellationToken cancellationToken)
    {
        if (plans.FirstOrDefault(plan => plan.Record.Id == MoodleSurveyReplies.GetFirstId(plan.Record)) is not { } first)
        {
            return;
        }

        var item = await _items.FindAsync(GetWork(first).ItemId, cancellationToken);
        var survey = await ReadSurveyAsync(context, first, cancellationToken);

        if (survey is null || !await _items.PublishAsync(item, context.Run.UserId, withChanges: false, cancellationToken))
        {
            foreach (var plan in plans)
            {
                plan.Target = default;
                plan.Skip(MoodleReasons.NoQuestions);
            }

            return;
        }

        var responses = new List<SurveyResponse>();

        foreach (var reply in first.Record.Children)
        {
            var response = ToResponse(reply, survey, item.Version.Definition, out _);

            response.CompletedUtc = ToDay(response.CompletedUtc);
            response.StartedUtc = response.CompletedUtc ?? default;
            response.LastActivityUtc = response.StartedUtc;
            response.Context = new RecordRef(LearningSurveyContexts.EnrollmentKind, SurveyAnonymity.HiddenContextId);
            responses.Add(response);
        }

        await _responses.ReplaceAnonymousAsync(item, responses, cancellationToken);

        foreach (var plan in plans)
        {
            plan.Target = new RecordRef(MoodleTargetKinds.Survey, item.Survey.ItemId);
            plan.TargetVersion = first.Record.Get(MoodleSurveyReplies.Count);
        }
    }

    private static async Task<MoodleSurvey> ReadSurveyAsync(MoodleCarryContext context, MoodleCarryPlan plan, CancellationToken cancellationToken)
        => MoodleReplyMapper.Read(await (await MoodleActivityContents.GetAsync(context.Source)).OpenAsync(plan.GroupId, plan.Record.Get("coursemoduleid"), cancellationToken));

    private static SurveyResponse ToResponse(MoodleRecord reply, MoodleSurvey survey, SurveyDefinition definition, out bool isText)
    {
        var answeredUtc = reply.GetTimeUtc("timemodified") ?? default;
        var response = new SurveyResponse
        {
            AttemptNumber = 1,
            Status = SurveyResponseStatus.Completed,
            Grading = GradingStatus.NotScored,
            Completions = 1,
            StartedUtc = answeredUtc,
            LastActivityUtc = answeredUtc,
            CompletedUtc = answeredUtc,
        };

        isText = !MoodleReplyMapper.Apply(response, reply, survey, definition);

        return response;
    }

    private static DateTime? ToDay(DateTime? utc)
        => utc is { } value ? DateTime.SpecifyKind(value.Date.AddHours(12), DateTimeKind.Utc) : null;

    // The other rows of a choice that takes several options went the way of the first.
    private void AddOtherRows(MoodleCarryPlan plan)
    {
        plan.Parts.Clear();

        foreach (var id in (plan.Record.Get(MoodleSurveyReplies.OtherRows) ?? string.Empty).Split(',', StringSplitOptions.RemoveEmptyEntries))
        {
            plan.Parts.Add(new MoodleCarryPart(Kind, new MoodleCarryPlan(new MoodleRecord(Kind, id, plan.Record.Values))
            {
                Outcome = plan.Outcome,
                Reason = plan.Reason,
                Target = plan.Target,
                TargetVersion = plan.TargetVersion,
                SourceHash = plan.SourceHash,
                GroupId = plan.GroupId,
                Label = plan.Label,
            }));
        }
    }
}
