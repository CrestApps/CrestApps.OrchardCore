using CrestApps.OrchardCore.Learning.Certifications.Core.Services;
using CrestApps.OrchardCore.Learning.Certifications.Models;
using CrestApps.OrchardCore.Learning.Core.Surveys;
using CrestApps.OrchardCore.Learning.Models;
using CrestApps.OrchardCore.Ledgers;
using CrestApps.OrchardCore.Skills.Models;
using CrestApps.OrchardCore.Skills.Services;
using CrestApps.OrchardCore.Surveys.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.Learning.Certifications.Services;

/// <summary>
/// What the review of a completed enrollment whose result changed offers about certifications and credits: the
/// certificates that rest on the enrollment, which may be revoked, and the credits it earned, which may be taken back.
/// Managing one enrollment never reaches a certificate earned elsewhere or credits of another source. The review action
/// providers, the Certification paths page and the AI tools all go through it.
/// </summary>
public sealed class EnrollmentReviewCertifications
{
    private readonly DefaultCertificationPathService _paths;
    private readonly ICertificationRecordService _records;
    private readonly ICertificationManager _certifications;
    private readonly IEducationCreditService _credits;
    private readonly IServiceProvider _services;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="EnrollmentReviewCertifications"/> class.
    /// </summary>
    public EnrollmentReviewCertifications(
        DefaultCertificationPathService paths,
        ICertificationRecordService records,
        ICertificationManager certifications,
        IEducationCreditService credits,
        IServiceProvider services,
        IStringLocalizer<EnrollmentReviewCertifications> stringLocalizer)
    {
        _paths = paths;
        _records = records;
        _certifications = certifications;
        _credits = credits;
        _services = services;
        S = stringLocalizer;
    }

    /// <summary>
    /// Lists the certificates that rest on an enrollment and are not revoked, with their name.
    /// </summary>
    /// <param name="enrollment">The enrollment.</param>
    /// <param name="cancellationToken">A token to cancel the call.</param>
    /// <returns>The certificates: the record id and a name (the certification and the number).</returns>
    public async Task<IReadOnlyList<(string RecordId, string Name)>> ListCertificatesAsync(Enrollment enrollment, CancellationToken cancellationToken = default)
    {
        var certificates = new List<(string RecordId, string Name)>();

        if (enrollment is null)
        {
            return certificates;
        }

        foreach (var (_, recordId) in (await _paths.ListRestingOnAsync(enrollment, AttemptEnrollments(cancellationToken), cancellationToken)).DistinctBy(item => item.RecordId))
        {
            var record = await _records.FindByIdAsync(recordId, cancellationToken);

            if (record is null || record.Status == CertificationStatus.Revoked)
            {
                continue;
            }

            var certification = await _certifications.FindByIdAsync(record.CertificationId, cancellationToken);

            certificates.Add((recordId, string.Join(' ', new[] { certification?.Name, record.Number }.Where(value => !string.IsNullOrEmpty(value)))));
        }

        return certificates;
    }

    /// <summary>
    /// Whether a certificate may be revoked from an enrollment's review: the enrollment needs review and the
    /// certificate rests on it.
    /// </summary>
    /// <param name="enrollment">The enrollment.</param>
    /// <param name="recordId">The certificate record.</param>
    /// <param name="cancellationToken">A token to cancel the call.</param>
    /// <returns><see langword="true"/> when it may.</returns>
    public Task<bool> CanRevokeAsync(Enrollment enrollment, string recordId, CancellationToken cancellationToken = default)
        => _paths.CanRevokeFromReviewAsync(enrollment, recordId, AttemptEnrollments(cancellationToken), cancellationToken);

    /// <summary>
    /// Revokes a certificate from an enrollment's review, with a reason that names the enrollment.
    /// </summary>
    /// <param name="enrollment">The enrollment.</param>
    /// <param name="recordId">The certificate record.</param>
    /// <param name="actor">Who revokes it.</param>
    /// <param name="cancellationToken">A token to cancel the call.</param>
    /// <returns>The result of the revocation.</returns>
    public Task<SkillsResult> RevokeAsync(Enrollment enrollment, string recordId, string actor, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(enrollment);

        return _services.GetRequiredService<ICertificateIssuer>().RevokeAsync(recordId, actor, S["Revoked after the review of enrollment {0}.", enrollment.Number ?? enrollment.ItemId], cancellationToken);
    }

    /// <summary>
    /// Lists the credits an enrollment earned that can still be taken back.
    /// </summary>
    /// <param name="enrollment">The enrollment.</param>
    /// <param name="cancellationToken">A token to cancel the call.</param>
    /// <returns>The credit entries.</returns>
    public Task<IReadOnlyList<QuantityLedgerEntry>> ListCreditsAsync(Enrollment enrollment, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(enrollment);

        return _credits.ListReversibleAsync(enrollment.UserId, enrollment.ItemId, cancellationToken);
    }

    /// <summary>
    /// Takes back the credits an enrollment under review earned, with a reason that names the enrollment. Nothing is
    /// taken back when the enrollment does not need review.
    /// </summary>
    /// <param name="enrollment">The enrollment.</param>
    /// <param name="actor">Who takes them back.</param>
    /// <param name="cancellationToken">A token to cancel the call.</param>
    /// <returns>How many entries were reversed.</returns>
    public async Task<int> ReverseCreditsAsync(Enrollment enrollment, string actor, CancellationToken cancellationToken = default)
    {
        if (enrollment is not { NeedsReview: true })
        {
            return 0;
        }

        return await _credits.ReverseAsync(enrollment.UserId, enrollment.ItemId, actor, S["Taken back after the review of enrollment {0}.", enrollment.Number ?? enrollment.ItemId], cancellationToken);
    }

    // A survey attempt names the enrollment it was taken in through its context.
    private Func<string, Task<string>> AttemptEnrollments(CancellationToken cancellationToken)
    {
        var responses = _services.GetService<ISurveyResponseQueries>();

        return responses is null
            ? null
            : async responseId => LearningSurveyContexts.EnrollmentIdOf(await responses.FindByIdAsync(responseId, cancellationToken));
    }
}

/// <summary>
/// The texts of the Certifications pages that the AI tools give too.
/// </summary>
public sealed class CertificationsText
{
    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="CertificationsText"/> class.
    /// </summary>
    public CertificationsText(IStringLocalizer<CertificationsText> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <summary>
    /// Says what a review of external learning did.
    /// </summary>
    /// <param name="result">The review's result.</param>
    /// <returns>The text.</returns>
    public LocalizedString ReviewOutcome(ExternalLearningReviewResult result)
    {
        ArgumentNullException.ThrowIfNull(result);

        return result.Outcome switch
        {
            ExternalLearningReviewOutcome.Reviewed => result.Submission?.State == ExternalLearningState.Accepted ? S["Accepted: the credits are posted."] : S["Rejected."],
            ExternalLearningReviewOutcome.OwnLearning => S["You can't review your own external learning. Ask another reviewer."],
            ExternalLearningReviewOutcome.CreditsPosted => S["Credits were already posted for this external learning, so it can't be rejected."],
            ExternalLearningReviewOutcome.Busy => S["Someone else is reviewing this external learning. Try again in a moment."],
            ExternalLearningReviewOutcome.NotFound => S["The external learning was not found."],
            _ => S["This external learning was already reviewed."],
        };
    }
}
