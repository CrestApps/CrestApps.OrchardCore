using System.Globalization;
using CrestApps.OrchardCore.ContentTransfer.Ledger;
using CrestApps.OrchardCore.Learning.Moodle.Core.Records;
using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.Skills;
using CrestApps.OrchardCore.Skills.Models;
using CrestApps.OrchardCore.Skills.Services;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Learning.Moodle.Core.Moves.Certificates;

/// <summary>
/// Moves the certificates or badges people received, with the code they are checked by.
/// </summary>
internal sealed class MoodleCertificateCarrier : IMoodleRecordCarrier
{
    private const int MaxDocumentSize = 20 * 1024 * 1024;

    private readonly IMoodleCertificateReader _reader;
    private readonly IEnumerable<ICertificateImporter> _importers;
    private readonly IEnumerable<ICertificationRecordService> _records;
    private readonly IEnumerable<ICertificationManager> _certifications;
    private readonly ILocalClock _localClock;

    /// <summary>
    /// Initializes a new instance of the <see cref="MoodleCertificateCarrier"/> class.
    /// </summary>
    /// <param name="reader">The kind of certificates.</param>
    /// <param name="importers">Writes certificates. There is none while the feature is off.</param>
    /// <param name="records">The certificates of the site.</param>
    /// <param name="certifications">The certifications of the site.</param>
    /// <param name="localClock">The clock of the site.</param>
    public MoodleCertificateCarrier(
        IMoodleCertificateReader reader,
        IEnumerable<ICertificateImporter> importers,
        IEnumerable<ICertificationRecordService> records,
        IEnumerable<ICertificationManager> certifications,
        ILocalClock localClock)
    {
        _reader = reader;
        _importers = importers;
        _records = records;
        _certifications = certifications;
        _localClock = localClock;
    }

    /// <inheritdoc />
    public string Kind => _reader.IssueKind;

    /// <inheritdoc />
    public int Order => MoodleStageOrder.Certificates;

    /// <inheritdoc />
    public int BatchSize => 50;

    /// <inheritdoc />
    public async Task<IReadOnlyList<MoodleCarryPlan>> PlanAsync(MoodleCarryContext context, IReadOnlyList<MoodleRecord> records, CancellationToken cancellationToken = default)
    {
        var issues = new Dictionary<string, MoodleCertificateIssue>(StringComparer.Ordinal);

        foreach (var record in records)
        {
            issues[record.Id] = await _reader.ReadIssueAsync(context.Source, record, cancellationToken);
        }

        var entries = await context.FindAsync(Kind, records.Select(record => record.Id), cancellationToken);
        var types = await context.FindAsync(_reader.TypeKind, issues.Values.Select(issue => issue.TypeId), cancellationToken);
        var targets = types.Where(pair => pair.Value.Outcome.IsCarried()).ToDictionary(pair => pair.Key, pair => pair.Value.Target, StringComparer.Ordinal);
        var people = await context.FindTargetsAsync(MoodleTables.Users, records.Select(record => record.Get("userid")), cancellationToken);
        var plans = new List<MoodleCarryPlan>();

        foreach (var record in records)
        {
            var issue = issues[record.Id];
            var type = types.GetValueOrDefault(issue.TypeId ?? string.Empty);
            var plan = new MoodleCarryPlan(record) { GroupId = type?.GroupId, Label = type?.Label };

            plans.Add(plan);

            if (_importers.FirstOrDefault() is null)
            {
                plan.Skip(MoodleReasons.FeatureOff, SkillsConstants.Features.Skills);
            }
            else if (type is { Outcome: ImportOutcome.NotCarried, Reason.Code: MoodleReasons.ChosenNot })
            {
                plan.Skip(MoodleReasons.ChosenNot);
            }
            else if (MoodleCarryContext.HasParent(plan, targets, issue.TypeId, MoodleReasons.ParentNotBrought, out var certification) &&
                MoodleCarryContext.HasParent(plan, people, record.Get("userid"), MoodleReasons.PersonNotBrought, out var person))
            {
                plan.SourceHash = GetHash(issue, certification.Id, person.Id);
                plan.State = new MoodleCertificateWork(issue, certification.Id, person.Id);
                await CompareAsync(plan, entries.GetValueOrDefault(record.Id), cancellationToken);
            }
        }

        return plans;
    }

    /// <inheritdoc />
    public async Task CarryAsync(MoodleCarryContext context, IReadOnlyList<MoodleCarryPlan> plans, CancellationToken cancellationToken = default)
    {
        var people = await context.FindAsync(MoodleTables.Users, plans.Select(plan => plan.Record.Get("userid")), cancellationToken);

        foreach (var plan in plans.Where(plan => plan.IsWrite))
        {
            var work = (MoodleCertificateWork)plan.State;
            var certification = await _certifications.First().FindByIdAsync(work.CertificationId, cancellationToken);
            var result = await _importers.First().ImportAsync(new CertificateImport
            {
                Record = new CertificationRecord
                {
                    ItemId = plan.Target.Id,
                    CertificationId = work.CertificationId,
                    SubjectKind = SkillSubjectKind.User,
                    SubjectId = work.UserId,
                    SubjectName = people.GetValueOrDefault(plan.Record.Get("userid") ?? string.Empty)?.Label,
                    Status = work.Issue.RevokedUtc is null ? CertificationStatus.Valid : CertificationStatus.Revoked,
                    RevokedUtc = work.Issue.RevokedUtc,
                    IssuedOn = await GetDayAsync(work.Issue.IssuedUtc),
                    ExpiresOn = await GetDayAsync(work.Issue.ExpiresUtc),
                    Source = context.Run.SourceSystem,
                    SourceId = $"{Kind}:{plan.Record.Id}",
                    ExternalCode = work.Issue.Code,
                    ExternalIssuer = certification?.Issuer is { Length: > 0 } issuer ? issuer : GetHost(context.Source),
                },
                DocumentName = work.Issue.DocumentName,
                Document = await ReadDocumentAsync(context.Source, work.Issue, cancellationToken),
            }, cancellationToken);

            if (!result.Succeeded)
            {
                plan.Fail(MoodleReasons.Refused, string.Join(" ", result.Errors));

                continue;
            }

            plan.Target = new RecordRef(MoodleCertificateTargets.Certificate, result.Record.ItemId);
            plan.TargetVersion = GetVersion(result.Record);
        }
    }

    private async Task CompareAsync(MoodleCarryPlan plan, ImportLedgerEntry entry, CancellationToken cancellationToken)
    {
        if (entry is { Target.IsEmpty: false })
        {
            var record = await _records.First().FindByIdAsync(entry.Target.Id, cancellationToken);

            plan.TargetVersion = record is null ? null : GetVersion(record);
        }

        plan.Compare(entry, plan.TargetVersion);
    }

    // The daily check makes a valid certificate an expired one. That is no change by a person.
    private static string GetVersion(CertificationRecord record)
        => MoodleHash.Of(
            record.CertificationId,
            record.SubjectId,
            record.ExternalCode,
            Format(record.IssuedOn),
            Format(record.ExpiresOn),
            (record.Status == CertificationStatus.Expired ? CertificationStatus.Valid : record.Status).ToString());

    private static string GetHash(MoodleCertificateIssue issue, string certificationId, string userId)
        => MoodleHash.Of(certificationId, userId, issue.Code, Format(issue.IssuedUtc), Format(issue.ExpiresUtc), Format(issue.RevokedUtc), issue.DocumentHash);

    private static string Format(DateOnly? day)
        => day?.ToString("O", CultureInfo.InvariantCulture);

    private static string Format(DateTime? time)
        => time?.ToString("O", CultureInfo.InvariantCulture);

    private async Task<DateOnly?> GetDayAsync(DateTime? utc)
        => utc is { } time ? DateOnly.FromDateTime((await _localClock.ConvertToLocalAsync(time)).DateTime) : null;

    // Moodle doesn't say who issued a certificate, and the address of the site is what people know it by.
    private static string GetHost(IMoodleRecordSource source)
        => Uri.TryCreate(source.WwwRoot, UriKind.Absolute, out var root) ? root.Host : "Moodle";

    private static async Task<byte[]> ReadDocumentAsync(IMoodleRecordSource source, MoodleCertificateIssue issue, CancellationToken cancellationToken)
    {
        if (string.IsNullOrEmpty(issue.DocumentHash) || await source.OpenFileAsync(issue.DocumentHash, cancellationToken) is not { } stream)
        {
            return null;
        }

        await using (stream)
        {
            using var copy = new MemoryStream();
            var buffer = new byte[81920];
            int read;

            while ((read = await stream.ReadAsync(buffer, cancellationToken)) > 0)
            {
                if (copy.Length + read > MaxDocumentSize)
                {
                    return null;
                }

                copy.Write(buffer, 0, read);
            }

            return copy.ToArray();
        }
    }

    private sealed record MoodleCertificateWork(MoodleCertificateIssue Issue, string CertificationId, string UserId);
}
