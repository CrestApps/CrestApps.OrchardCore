using System.Runtime.CompilerServices;
using CrestApps.OrchardCore.ContentTransfer.Ledger;
using CrestApps.OrchardCore.Learning.Credentials;
using CrestApps.OrchardCore.Learning.Credentials.Models;
using CrestApps.OrchardCore.Learning.Credentials.Services;
using CrestApps.OrchardCore.Learning.Moodle.Core;
using CrestApps.OrchardCore.Learning.Moodle.Core.Moves;
using CrestApps.OrchardCore.Learning.Moodle.Core.Moves.Certificates;
using CrestApps.OrchardCore.Learning.Moodle.Core.Records;
using CrestApps.OrchardCore.Records;
using OrchardCore.ContentManagement;
using OrchardCore.Title.Models;

namespace CrestApps.OrchardCore.Learning.Moodle.Moves.Certificates;

/// <summary>
/// Makes a draft of a digital credential of each badge, for the people who earn it here. Badges people already have are
/// not signed again: they keep the code of Moodle.
/// </summary>
internal sealed class MoodleBadgeCredentialCarrier : IMoodleRecordCarrier
{
    private readonly IContentManager _contentManager;
    private readonly IEnumerable<ICredentialAwardService> _credentials;

    /// <summary>
    /// Initializes a new instance of the <see cref="MoodleBadgeCredentialCarrier"/> class.
    /// </summary>
    /// <param name="contentManager">The content manager.</param>
    /// <param name="credentials">The digital credentials. There are none while their feature is off.</param>
    public MoodleBadgeCredentialCarrier(
        IContentManager contentManager,
        IEnumerable<ICredentialAwardService> credentials)
    {
        _contentManager = contentManager;
        _credentials = credentials;
    }

    /// <inheritdoc />
    public string Kind => MoodleLedgerKinds.BadgeCredentials;

    /// <inheritdoc />
    public int Order => MoodleStageOrder.Certificates;

    /// <inheritdoc />
    public bool CanRead(IMoodleRecordSource source)
        => _credentials.Any() && source.Tables.Contains(MoodleTables.Badges);

    /// <inheritdoc />
    public async IAsyncEnumerable<MoodleRecord> ReadAsync(MoodleCarryContext context, [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        await foreach (var badge in context.Source.ReadAsync(MoodleTables.Badges, cancellationToken))
        {
            if (!context.Answers.Is(MoodleCertificateAnswers.For(MoodleTables.Badges, badge.Id), MoodleCertificateAnswers.None))
            {
                yield return badge;
            }
        }
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<MoodleCarryPlan>> PlanAsync(MoodleCarryContext context, IReadOnlyList<MoodleRecord> records, CancellationToken cancellationToken = default)
    {
        var entries = await context.FindAsync(Kind, records.Select(record => record.Id), cancellationToken);
        var certifications = await context.FindTargetsAsync(MoodleTables.Badges, records.Select(record => record.Id), cancellationToken);
        var plans = new List<MoodleCarryPlan>();

        foreach (var record in records)
        {
            var plan = new MoodleCarryPlan(record) { Label = record.Get("name"), SourceHash = MoodleHash.Of(record.Id) };

            plans.Add(plan);

            if (!MoodleCarryContext.HasParent(plan, certifications, record.Id, MoodleReasons.ParentNotBrought, out var certification))
            {
                continue;
            }

            var entry = entries.GetValueOrDefault(record.Id);
            var version = entry is { Target.IsEmpty: false } && await _contentManager.GetAsync(entry.Target.Id, VersionOptions.Latest) is not null ? entry.TargetVersion : null;

            plan.State = certification.Id;
            plan.TargetVersion = version;
            // Once it is there it belongs to whoever edits and publishes it.
            plan.Compare(entry, version);
        }

        return plans;
    }

    /// <inheritdoc />
    public async Task CarryAsync(MoodleCarryContext context, IReadOnlyList<MoodleCarryPlan> plans, CancellationToken cancellationToken = default)
    {
        var reader = new MoodleBadgeReader();

        foreach (var plan in plans.Where(plan => plan.Outcome == ImportOutcome.Created))
        {
            var badge = await reader.ReadTypeAsync(context.Source, plan.Record, cancellationToken);
            var item = await _contentManager.NewAsync(CredentialsConstants.ContentTypes.CredentialDefinition);
            var certificationId = (string)plan.State;

            item.DisplayText = MoodleCertificateTypeCarrier.GetName(plan.Record, badge);
            item.Alter<TitlePart>(part => part.Title = item.DisplayText);
            item.Alter<CredentialDefinitionPart>(part =>
            {
                part.Description = string.IsNullOrWhiteSpace(badge.Description) ? null : MoodleQuestionMapper.Plain(badge.Description);
                part.AchievementType = "Badge";
                part.CertificationId = certificationId;
                part.ValidityMonths = badge.ValidityMonths;
                part.Rules = [new CredentialAwardRule { Kind = CredentialsConstants.RuleKinds.CertificationIssued, TargetId = certificationId }];
            });
            await _contentManager.CreateAsync(item, VersionOptions.Draft);

            plan.Target = new RecordRef(RecordKinds.ContentItem, item.ContentItemId);
            plan.TargetVersion = item.ContentItemId;
        }
    }
}
