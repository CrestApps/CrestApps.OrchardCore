namespace CrestApps.OrchardCore.TaxBandits.Services;

/// <summary>
/// The ids TaxBandits gave a return, kept with the submission as one text.
/// </summary>
/// <param name="SubmissionId">The submission it is in.</param>
/// <param name="RecordId">The return's id, or <see langword="null"/> for a set of statements, which each have their own.</param>
public sealed record TaxBanditsReturnId(string SubmissionId, string RecordId = null)
{
    /// <summary>
    /// Reads the ids kept with a submission.
    /// </summary>
    /// <param name="value">The text.</param>
    /// <returns>The ids, or <see langword="null"/>.</returns>
    public static TaxBanditsReturnId Parse(string value)
        => value?.Split('/') switch
        {
            [{ Length: > 0 } submissionId, { Length: > 0 } recordId] => new TaxBanditsReturnId(submissionId, recordId),
            [{ Length: > 0 } submissionId] => new TaxBanditsReturnId(submissionId),
            _ => null,
        };

    /// <inheritdoc />
    public override string ToString()
        => RecordId is null ? SubmissionId : $"{SubmissionId}/{RecordId}";
}
