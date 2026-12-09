using CrestApps.OrchardCore.Surveys.Core.Invitations;
using CrestApps.OrchardCore.Surveys.Models;
using CrestApps.OrchardCore.Surveys.Services;

namespace CrestApps.OrchardCore.Surveys.Core.Access;

/// <summary>
/// Replaces a survey's anonymity secret that this server can't read any more, the explicit administrator action that
/// ends the fail-closed state. Per-person limits start over and invitation links already sent stop working; the
/// invitations' stored token hashes are re-issued so sending them again sends working links. A secret that can still be
/// read is kept. The access and settings page and the AI tools reset a secret through it; the secret is never shown.
/// </summary>
public sealed class SurveyAnonymitySecretReset
{
    private readonly SurveyAnonymitySecrets _secrets;
    private readonly ISurveyAuditTrail _auditTrail;
    private readonly IEnumerable<SurveyInvitationService> _invitations;

    /// <summary>
    /// Initializes a new instance of the <see cref="SurveyAnonymitySecretReset"/> class.
    /// </summary>
    /// <param name="secrets">The anonymity secrets.</param>
    /// <param name="auditTrail">The audit trail.</param>
    /// <param name="invitations">The invitation service, while the Invitations feature is on.</param>
    public SurveyAnonymitySecretReset(
        SurveyAnonymitySecrets secrets,
        ISurveyAuditTrail auditTrail,
        IEnumerable<SurveyInvitationService> invitations)
    {
        _secrets = secrets;
        _auditTrail = auditTrail;
        _invitations = invitations;
    }

    /// <summary>
    /// Gets whether a survey's secret can't be read any more, so it may be reset.
    /// </summary>
    /// <param name="survey">The survey.</param>
    /// <returns><see langword="true"/> when the secret is unreadable.</returns>
    public bool CanReset(Survey survey)
        => !_secrets.CanReveal(survey);

    /// <summary>
    /// Resets a survey's unreadable secret, re-issues its invitation tokens and records the change in the audit trail.
    /// </summary>
    /// <param name="survey">The survey.</param>
    /// <param name="actorId">The person who resets it.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns><see langword="true"/> when the secret was reset; <see langword="false"/> when it can be read and was kept.</returns>
    public async Task<bool> ResetAsync(Survey survey, string actorId, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(survey);

        if (!CanReset(survey))
        {
            return false;
        }

        await _secrets.ResetAsync(survey, cancellationToken);

        foreach (var invitations in _invitations)
        {
            await invitations.ReissueTokensAsync(survey, cancellationToken);
        }

        await _auditTrail.RecordAsync(SurveyAuditEvents.AccessChanged, new SurveyAuditEntry
        {
            ActorId = actorId,
            SurveyId = survey.ItemId,
            SurveyName = survey.Name,
        }, cancellationToken);

        return true;
    }
}
