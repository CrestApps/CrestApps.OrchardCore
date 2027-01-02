using System.Globalization;
using CrestApps.OrchardCore.ContentTransfer.Ledger;
using CrestApps.OrchardCore.Learning.Moodle.Core.Records;
using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.Skills;
using CrestApps.OrchardCore.Skills.Models;
using CrestApps.OrchardCore.Skills.Services;

namespace CrestApps.OrchardCore.Learning.Moodle.Core.Moves.Certificates;

/// <summary>
/// Makes certifications of the certificate activities or badges of a Moodle site, or finds the ones chosen for them.
/// </summary>
internal sealed class MoodleCertificateTypeCarrier : IMoodleRecordCarrier
{
    private const int MaxNameLength = 240;

    private readonly IMoodleCertificateReader _reader;
    private readonly IEnumerable<ICertificationManager> _certifications;

    /// <summary>
    /// Initializes a new instance of the <see cref="MoodleCertificateTypeCarrier"/> class.
    /// </summary>
    /// <param name="reader">The kind of certificates.</param>
    /// <param name="certifications">The certifications of the site. There are none while their feature is off.</param>
    public MoodleCertificateTypeCarrier(IMoodleCertificateReader reader, IEnumerable<ICertificationManager> certifications)
    {
        _reader = reader;
        _certifications = certifications;
    }

    /// <inheritdoc />
    public string Kind => _reader.TypeKind;

    /// <inheritdoc />
    public int Order => MoodleStageOrder.Certificates;

    /// <inheritdoc />
    public async Task<IReadOnlyList<MoodleCarryPlan>> PlanAsync(MoodleCarryContext context, IReadOnlyList<MoodleRecord> records, CancellationToken cancellationToken = default)
    {
        var entries = await context.FindAsync(Kind, records.Select(record => record.Id), cancellationToken);
        var plans = new List<MoodleCarryPlan>();

        foreach (var record in records)
        {
            var type = await _reader.ReadTypeAsync(context.Source, record, cancellationToken);
            var name = GetName(record, type);
            var plan = new MoodleCarryPlan(record)
            {
                GroupId = type.CourseId,
                Label = name,
                SourceHash = MoodleHash.Of(name, type.Description, type.Issuer, type.ValidityMonths?.ToString(CultureInfo.InvariantCulture)),
                State = type,
            };

            plans.Add(plan);
            await PlanAsync(context, plan, entries.GetValueOrDefault(record.Id), name, cancellationToken);
        }

        return plans;
    }

    /// <inheritdoc />
    public async Task CarryAsync(MoodleCarryContext context, IReadOnlyList<MoodleCarryPlan> plans, CancellationToken cancellationToken = default)
    {
        foreach (var plan in plans.Where(plan => plan.IsWrite))
        {
            var manager = _certifications.First();
            var type = (MoodleCertificateType)plan.State;
            var isNew = plan.Outcome == ImportOutcome.Created;
            var certification = isNew ? await manager.NewAsync(cancellationToken: cancellationToken) : await manager.FindByIdAsync(plan.Target.Id, cancellationToken);
            var taken = await manager.FindByNameAsync(plan.Label, cancellationToken);

            certification.Name = taken is null || taken.ItemId == certification.ItemId ? plan.Label : isNew ? await FindFreeNameAsync(manager, plan.Label, cancellationToken) : certification.Name;
            certification.Description = string.IsNullOrWhiteSpace(type.Description) ? null : MoodleQuestionMapper.Plain(type.Description);
            certification.Issuer = type.Issuer;
            certification.ValidityMonths = type.ValidityMonths;

            var validation = await manager.ValidateAsync(certification, cancellationToken);

            if (!validation.Succeeded)
            {
                plan.Fail(MoodleReasons.Refused, string.Join(" ", validation.Errors.Select(error => error.ErrorMessage)));

                continue;
            }

            if (isNew)
            {
                await manager.CreateAsync(certification, cancellationToken);
            }
            else
            {
                await manager.UpdateAsync(certification, cancellationToken: cancellationToken);
            }

            plan.Target = new RecordRef(MoodleCertificateTargets.Certification, certification.ItemId);
            plan.TargetVersion = GetVersion(certification);
        }
    }

    /// <summary>
    /// Gets the name of a certificate activity or badge.
    /// </summary>
    /// <param name="record">The row.</param>
    /// <param name="type">What it says.</param>
    /// <returns>The name.</returns>
    public static string GetName(MoodleRecord record, MoodleCertificateType type)
    {
        var name = string.IsNullOrWhiteSpace(type.Name) ? record.Id : type.Name.Trim();

        return name.Length <= MaxNameLength ? name : name[..MaxNameLength].TrimEnd();
    }

    private static string GetVersion(Certification certification)
        => MoodleHash.Of(certification.Name, certification.Description, certification.Issuer, certification.ValidityMonths?.ToString(CultureInfo.InvariantCulture));

    private async Task PlanAsync(MoodleCarryContext context, MoodleCarryPlan plan, ImportLedgerEntry entry, string name, CancellationToken cancellationToken)
    {
        if (_certifications.FirstOrDefault() is not { } manager)
        {
            plan.Skip(MoodleReasons.FeatureOff, SkillsConstants.Features.Skills);

            return;
        }

        var answer = context.Answers.Get(MoodleCertificateAnswers.For(Kind, plan.Record.Id));

        if (answer is null or MoodleCertificateAnswers.None)
        {
            plan.Skip(answer is null ? MoodleReasons.Unanswered : MoodleReasons.ChosenNot);

            return;
        }

        if (answer != MoodleCertificateAnswers.New)
        {
            if (await manager.FindByIdAsync(answer, cancellationToken) is not { } chosen)
            {
                plan.Skip(MoodleReasons.CertificationMissing);

                return;
            }

            // It was here before the move, so nothing of it changes.
            plan.Target = new RecordRef(MoodleCertificateTargets.Certification, chosen.ItemId);
            plan.Settle(entry?.Target == plan.Target ? ImportOutcome.Unchanged : ImportOutcome.Matched);

            return;
        }

        // One that was chosen for an earlier run is not the one made for this badge.
        if (entry is { Target.IsEmpty: false, TargetVersion: not null })
        {
            var certification = await manager.FindByIdAsync(entry.Target.Id, cancellationToken);

            plan.TargetVersion = certification is null ? null : GetVersion(certification);
            plan.Compare(entry, plan.TargetVersion);

            return;
        }

        plan.Settle(ImportOutcome.Created);
    }

    private static async Task<string> FindFreeNameAsync(ICertificationManager manager, string name, CancellationToken cancellationToken)
    {
        for (var number = 2; ; number++)
        {
            var free = $"{name} ({number})";

            if (await manager.FindByNameAsync(free, cancellationToken) is null)
            {
                return free;
            }
        }
    }
}
