using CrestApps.OrchardCore.ContentTransfer.Ledger;
using CrestApps.OrchardCore.Learning.Moodle.Core;
using CrestApps.OrchardCore.Learning.Moodle.Core.Moves;
using CrestApps.OrchardCore.Learning.Moodle.Core.Records;
using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.Users;

namespace CrestApps.OrchardCore.Learning.Moodle.Moves.Cohorts;

/// <summary>
/// Carries the cohorts of a Moodle site.
/// </summary>
internal class MoodleCohortCarrier : IMoodleRecordCarrier
{
    private const int MaxNameLength = 240;
    private const int MaxIdLength = 50;

    private readonly IEnumerable<ICohortService> _cohorts;

    /// <summary>
    /// Initializes a new instance of the <see cref="MoodleCohortCarrier"/> class.
    /// </summary>
    /// <param name="cohorts">The cohorts of the site. There are none while their feature is off.</param>
    public MoodleCohortCarrier(IEnumerable<ICohortService> cohorts)
    {
        _cohorts = cohorts;
    }

    /// <inheritdoc />
    public virtual string Kind => MoodleTables.Cohorts;

    /// <inheritdoc />
    public int Order => MoodleStageOrder.Cohorts;

    private ICohortService Cohorts => _cohorts.FirstOrDefault();

    /// <inheritdoc />
    public async Task<IReadOnlyList<MoodleCarryPlan>> PlanAsync(MoodleCarryContext context, IReadOnlyList<MoodleRecord> records, CancellationToken cancellationToken = default)
    {
        var entries = await context.FindAsync(Kind, records.Select(record => record.Id), cancellationToken);
        var plans = new List<MoodleCarryPlan>();

        foreach (var record in records)
        {
            var name = GetName(context, record);
            var plan = new MoodleCarryPlan(record) { Label = name, SourceHash = MoodleHash.Of(name, GetDescription(record)) };

            plans.Add(plan);

            if (!IsWanted(context))
            {
                plan.Skip(MoodleReasons.ChosenNot);
            }
            else if (Cohorts is null)
            {
                plan.Skip(MoodleReasons.FeatureOff, UsersConstants.Feature.Cohorts);
            }
            else
            {
                await PlanAsync(context, plan, entries.GetValueOrDefault(record.Id), name, cancellationToken);
            }
        }

        return plans;
    }

    /// <inheritdoc />
    public async Task CarryAsync(MoodleCarryContext context, IReadOnlyList<MoodleCarryPlan> plans, CancellationToken cancellationToken = default)
    {
        foreach (var plan in plans.Where(plan => plan.IsWrite))
        {
            var name = GetName(context, plan.Record);
            var description = GetDescription(plan.Record);
            var result = plan.Outcome == ImportOutcome.Updated
                ? await Cohorts.UpdateAsync(plan.Target.Id, (string)plan.State, description, cancellationToken)
                : await CreateAsync(name, description, plan.Record.Get("idnumber"), cancellationToken);

            if (result.Cohort is null)
            {
                plan.Fail(MoodleReasons.Refused, string.Join(" ", result.Errors));

                continue;
            }

            plan.Target = new RecordRef(MoodleTargetKinds.Cohort, result.Cohort.CohortId);
            plan.TargetVersion = GetVersion(result.Cohort);
        }
    }

    /// <summary>
    /// Gets the name of the cohort.
    /// </summary>
    /// <param name="context">The run.</param>
    /// <param name="record">The row.</param>
    /// <returns>The name.</returns>
    protected virtual string GetName(MoodleCarryContext context, MoodleRecord record)
        => Shorten(record.Get("name"), record.Id);

    /// <summary>
    /// Gets whether such records are brought.
    /// </summary>
    /// <param name="context">The run.</param>
    /// <returns><see langword="true"/> when they are.</returns>
    protected virtual bool IsWanted(MoodleCarryContext context)
        => true;

    /// <summary>
    /// Gets whether the people may join a cohort here that has the same name.
    /// </summary>
    /// <param name="context">The run.</param>
    /// <returns><see langword="true"/> when they may.</returns>
    protected virtual bool JoinsSameName(MoodleCarryContext context)
        => !context.Answers.Is(MoodleCohortAnswers.SameName, MoodleCohortAnswers.New);

    /// <summary>
    /// Cuts a name to what fits.
    /// </summary>
    /// <param name="name">The name.</param>
    /// <param name="fallback">The name when it is empty.</param>
    /// <returns>The name.</returns>
    protected static string Shorten(string name, string fallback)
    {
        name = string.IsNullOrWhiteSpace(name) ? fallback : name.Trim();

        return name.Length <= MaxNameLength ? name : name[..MaxNameLength].TrimEnd();
    }

    private static string GetDescription(MoodleRecord record)
        => string.IsNullOrWhiteSpace(record.Get("description")) ? null : MoodleQuestionMapper.Plain(record.Get("description"));

    private static string GetVersion(Cohort cohort)
        => MoodleHash.Of(cohort.Name, cohort.Description);

    private async Task PlanAsync(MoodleCarryContext context, MoodleCarryPlan plan, ImportLedgerEntry entry, string name, CancellationToken cancellationToken)
    {
        if (entry is { Target.IsEmpty: false })
        {
            var cohort = await Cohorts.FindByIdAsync(entry.Target.Id, cancellationToken);

            plan.TargetVersion = cohort is null ? null : GetVersion(cohort);

            if (cohort is not null && entry.TargetVersion is null)
            {
                // It was here before the move, so its name stays.
                plan.Target = entry.Target;
                plan.TargetVersion = null;
                plan.Settle(ImportOutcome.Unchanged);

                return;
            }

            plan.Compare(entry, plan.TargetVersion);

            if (plan.Outcome == ImportOutcome.Updated)
            {
                plan.State = await Cohorts.FindByNameAsync(name, cancellationToken) is { } other && other.CohortId != cohort.CohortId ? cohort.Name : name;
            }

            return;
        }

        if (JoinsSameName(context) && await Cohorts.FindByNameAsync(name, cancellationToken) is { } same)
        {
            plan.Target = new RecordRef(MoodleTargetKinds.Cohort, same.CohortId);
            plan.Settle(ImportOutcome.Matched);

            return;
        }

        plan.Settle(ImportOutcome.Created);
    }

    private async Task<CohortResult> CreateAsync(string name, string description, string idNumber, CancellationToken cancellationToken)
    {
        // A course backup names the cohorts of its sync by this number, so the same number here finds them.
        var id = idNumber?.Trim();

        if (string.IsNullOrEmpty(id) || id.Length > MaxIdLength || await Cohorts.FindByIdAsync(id, cancellationToken) is not null)
        {
            id = null;
        }

        var free = name;

        for (var number = 2; await Cohorts.FindByNameAsync(free, cancellationToken) is not null; number++)
        {
            free = $"{name} ({number})";
        }

        return await Cohorts.CreateAsync(free, description, id, cancellationToken);
    }
}
