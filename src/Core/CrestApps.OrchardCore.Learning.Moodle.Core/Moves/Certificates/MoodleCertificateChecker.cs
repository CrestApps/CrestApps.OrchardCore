using System.Globalization;
using CrestApps.OrchardCore.Learning.Moodle.Core.Moves.Comparisons;
using CrestApps.OrchardCore.Skills.Models;
using CrestApps.OrchardCore.Skills.Services;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Learning.Moodle.Core.Moves.Certificates;

/// <summary>
/// Compares the certificates or badges people received with the ones here, and finds each by its old code as a visitor
/// of the verification page does.
/// </summary>
internal sealed class MoodleCertificateChecker : MoodleRecordChecker
{
    private readonly IMoodleCertificateReader _reader;
    private readonly IEnumerable<ICertificationRecordService> _records;
    private readonly ILocalClock _localClock;

    /// <summary>
    /// Initializes a new instance of the <see cref="MoodleCertificateChecker"/> class.
    /// </summary>
    /// <param name="reader">The kind of certificates.</param>
    /// <param name="records">The certificates of the site.</param>
    /// <param name="clock">The clock.</param>
    /// <param name="localClock">The clock of the site.</param>
    public MoodleCertificateChecker(
        IMoodleCertificateReader reader,
        IEnumerable<ICertificationRecordService> records,
        IClock clock,
        ILocalClock localClock)
        : base(clock, localClock)
    {
        _reader = reader;
        _records = records;
        _localClock = localClock;
    }

    /// <inheritdoc />
    public override string Kind => _reader.IssueKind;

    /// <inheritdoc />
    public override int Order => MoodleStageOrder.Certificates;

    /// <inheritdoc />
    protected override async Task CompareAsync(MoodleCarryContext context, IReadOnlyList<MoodleRecordCheck> checks, CancellationToken cancellationToken)
    {
        foreach (var check in checks)
        {
            if (_records.FirstOrDefault() is not { } records || await records.FindByIdAsync(check.Target.Id, cancellationToken) is not { } certificate)
            {
                check.Miss();

                continue;
            }

            var issue = await _reader.ReadIssueAsync(context.Source, check.Record, cancellationToken);
            var found = string.IsNullOrWhiteSpace(issue.Code) ? null : await records.FindByExternalCodeAsync(issue.Code, cancellationToken);

            check.Comparison
                .Text(MoodleComparedFields.Code, issue.Code, found is null || found.Any(record => record.ItemId == certificate.ItemId) ? certificate.ExternalCode : null)
                .Text(MoodleComparedFields.IssuedOn, await GetDayAsync(issue.IssuedUtc), Format(certificate.IssuedOn));

            if (issue.ExpiresUtc is not null)
            {
                check.Comparison.Text(MoodleComparedFields.ExpiresOn, await GetDayAsync(issue.ExpiresUtc), Format(certificate.ExpiresOn));
            }

            check.Comparison.Flag(MoodleComparedFields.Withdrawn, issue.RevokedUtc is not null, certificate.Status == CertificationStatus.Revoked);
            check.Settle();
        }
    }

    private async Task<string> GetDayAsync(DateTime? utc)
        => utc is { } time ? Format(DateOnly.FromDateTime((await _localClock.ConvertToLocalAsync(time)).DateTime)) : null;

    private static string Format(DateOnly? day)
        => day?.ToString(MoodleComparison.DayFormat, CultureInfo.InvariantCulture);
}
