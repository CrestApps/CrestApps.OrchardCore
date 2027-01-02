using CrestApps.OrchardCore.Learning.Moodle.Core.Records;

namespace CrestApps.OrchardCore.Learning.Moodle.Core.Moves.Certificates;

/// <summary>
/// The badges of Moodle. A course backup has the badges and not who received them.
/// </summary>
internal sealed class MoodleBadgeReader : IMoodleCertificateReader
{
    private const double DaysInMonth = 365.25 / 12;

    public string TypeKind => MoodleTables.Badges;

    public string IssueKind => MoodleTables.BadgeIssues;

    public ValueTask<MoodleCertificateType> ReadTypeAsync(IMoodleRecordSource source, MoodleRecord record, CancellationToken cancellationToken = default)
        => ValueTask.FromResult(new MoodleCertificateType
        {
            Name = record.Get("name"),
            Description = record.Get("description"),
            Issuer = record.Get("issuername"),
            CourseId = record.Get("courseid") is { Length: > 0 } courseId && courseId != "0" ? courseId : null,
            // Moodle counts seconds, and people who set it think in months or years.
            ValidityMonths = record.GetNumber("expireperiod") is > 0 and var seconds ? Math.Max(1, (int)Math.Min(1200, Math.Round(seconds / 86400d / DaysInMonth))) : null,
        });

    public ValueTask<MoodleCertificateIssue> ReadIssueAsync(IMoodleRecordSource source, MoodleRecord record, CancellationToken cancellationToken = default)
        => ValueTask.FromResult(new MoodleCertificateIssue
        {
            TypeId = record.Get("badgeid"),
            Code = record.Get("uniquehash"),
            IssuedUtc = record.GetTimeUtc("dateissued"),
            ExpiresUtc = record.GetTimeUtc("dateexpire"),
        });
}
