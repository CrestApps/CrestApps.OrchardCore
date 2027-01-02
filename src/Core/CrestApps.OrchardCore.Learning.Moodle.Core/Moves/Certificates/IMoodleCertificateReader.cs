using CrestApps.OrchardCore.Learning.Moodle.Core.Records;

namespace CrestApps.OrchardCore.Learning.Moodle.Core.Moves.Certificates;

/// <summary>
/// Understands the tables of one kind of certificates of Moodle, such as the ones of a plug-in. Register it with
/// <see cref="MoodleCertificateServiceCollectionExtensions.AddMoodleCertificateReader{TReader}"/>.
/// </summary>
public interface IMoodleCertificateReader
{
    /// <summary>
    /// Gets the table of what people can receive.
    /// </summary>
    string TypeKind { get; }

    /// <summary>
    /// Gets the table of what people received. Its rows name the person in the column <c>userid</c>.
    /// </summary>
    string IssueKind { get; }

    /// <summary>
    /// Reads what people can receive.
    /// </summary>
    /// <param name="source">What is moved.</param>
    /// <param name="record">A row of <see cref="TypeKind"/>.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The kind of certificate.</returns>
    ValueTask<MoodleCertificateType> ReadTypeAsync(IMoodleRecordSource source, MoodleRecord record, CancellationToken cancellationToken = default);

    /// <summary>
    /// Reads what a person received.
    /// </summary>
    /// <param name="source">What is moved.</param>
    /// <param name="record">A row of <see cref="IssueKind"/>.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The certificate of the person.</returns>
    ValueTask<MoodleCertificateIssue> ReadIssueAsync(IMoodleRecordSource source, MoodleRecord record, CancellationToken cancellationToken = default);
}
