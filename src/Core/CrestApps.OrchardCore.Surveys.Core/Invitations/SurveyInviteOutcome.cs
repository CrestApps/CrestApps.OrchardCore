using CrestApps.Core;
using CrestApps.OrchardCore.Surveys.Core.Services;
using CrestApps.OrchardCore.Surveys.Models;
using CrestApps.OrchardCore.Surveys.Services;

namespace CrestApps.OrchardCore.Surveys.Core.Invitations;

/// <summary>
/// What adding people to an invitation list did: the problems that stopped it, or a result per person and the counts the
/// page and the AI tools report.
/// </summary>
public sealed class SurveyInviteOutcome
{
    /// <summary>
    /// Gets or sets the problems that stopped the invitations; when there are any, nobody was invited.
    /// </summary>
    public IReadOnlyList<SurveyFieldError> Errors { get; set; } = [];

    /// <summary>
    /// Gets or sets a result per person invited, in order. Their personal links are for the sender only: never show them.
    /// </summary>
    public IReadOnlyList<SurveyInvitationResult> Results { get; set; } = [];

    /// <summary>
    /// Gets or sets how many people were asked for, before the most one invite takes.
    /// </summary>
    public int Requested { get; set; }

    /// <summary>
    /// Gets or sets whether more people were asked for than one invite takes, so only the first ones were invited.
    /// </summary>
    public bool Truncated { get; set; }

    /// <summary>
    /// Gets or sets whether the survey's anonymity secret can't be read on this server, so nothing was sent.
    /// </summary>
    public bool SecretUnreadable { get; set; }

    /// <summary>
    /// Gets or sets whether the invitations were sent now.
    /// </summary>
    public bool SendNow { get; set; }

    /// <summary>
    /// Gets whether people were invited.
    /// </summary>
    public bool Succeeded => Errors.Count == 0 && !SecretUnreadable;

    /// <summary>
    /// Gets how many people were invited.
    /// </summary>
    public int Invited => Results.Count(result => result.Succeeded);

    /// <summary>
    /// Gets how many people were already on the list and were left as they were, because another send of invitations was
    /// going out.
    /// </summary>
    public int LeftAsTheyWere => Count(result => result.Error == SurveyErrorCode.Busy && result.Invitation is not null);

    /// <summary>
    /// Gets how many people had already completed the survey through the list, so they were not invited again.
    /// </summary>
    public int AlreadyCompleted => Count(result => result.Error == SurveyErrorCode.InvitationUsed && result.Invitation is not null);

    /// <summary>
    /// Gets how many invitations went out now.
    /// </summary>
    public int Sent => SendNow ? Count(result => result.Succeeded && result.Invitation.SentUtc is not null && result.Invitation.Status != SurveyInvitationStatus.OptedOut) : 0;

    /// <summary>
    /// Gets how many invitations were held to be sent later: the day's e-mail limit was reached, another send was going
    /// out, or the mail server didn't take them. The hourly reminder run sends them.
    /// </summary>
    public int Waiting => SendNow ? Count(result => result.Succeeded && result.Invitation.TryGet<SurveyInvitationHold>(out var hold) && hold is not null) : 0;

    /// <summary>
    /// Gets how many invitations were not sent because their address opted out of survey invitations or must not be
    /// contacted. Opt-outs are checked when an invitation goes out.
    /// </summary>
    public int OptedOut => Count(result => result.Succeeded && result.Invitation.Status == SurveyInvitationStatus.OptedOut);

    private int Count(Func<SurveyInvitationResult, bool> predicate)
        => Results
            .Where(predicate)
            .Select(result => result.Invitation.ItemId)
            .Distinct(StringComparer.Ordinal)
            .Count();
}
