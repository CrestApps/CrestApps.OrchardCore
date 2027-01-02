using CrestApps.OrchardCore.Learning.Moodle.Core.Records;

namespace CrestApps.OrchardCore.Learning.Moodle.Core.Moves.Certificates;

/// <summary>
/// The certificates of the custom certificate plug-in. It keeps no PDF and no last day: it prints both again for every
/// download.
/// </summary>
internal sealed class MoodleCustomCertificateReader : IMoodleCertificateReader
{
    public string TypeKind => MoodleTables.Certificates;

    public string IssueKind => MoodleTables.CertificateIssues;

    public ValueTask<MoodleCertificateType> ReadTypeAsync(IMoodleRecordSource source, MoodleRecord record, CancellationToken cancellationToken = default)
        => ValueTask.FromResult(new MoodleCertificateType
        {
            Name = record.Get("name"),
            Description = record.Get("intro"),
            CourseId = record.Get("courseid") ?? record.Get("course"),
        });

    public ValueTask<MoodleCertificateIssue> ReadIssueAsync(IMoodleRecordSource source, MoodleRecord record, CancellationToken cancellationToken = default)
        => ValueTask.FromResult(new MoodleCertificateIssue
        {
            TypeId = record.Get("customcertid"),
            Code = record.Get("code"),
            IssuedUtc = record.GetTimeUtc("timecreated"),
        });
}
