using CrestApps.OrchardCore.Surveys.Models;

namespace CrestApps.OrchardCore.Surveys.Core.Runtime;

/// <summary>
/// What a response says about who gave it, next to its answers.
/// </summary>
internal static class SurveyResponseIdentity
{
    /// <summary>
    /// Removes everything that could tell who gave a response. Its answers stay.
    /// </summary>
    /// <param name="response">The response.</param>
    /// <returns><see langword="true"/> when something was removed.</returns>
    public static bool Remove(SurveyResponse response)
    {
        var changed = response.UserId is not null || response.Respondent is not null || response.IpAddress is not null
            || response.InvitationId is not null || response.InvitationSeal is not null || response.ResumeTokenHash is not null
            || response.RespondentKey is not null || response.Accommodation is not null || response.Number is not null
            || response.Context is not null || response.Variables.Count > 0 || response.Properties.Count > 0
            || response.Transcript.Count > 0;

        // The number comes from one sequence for the whole site, in the order responses start: next to a named
        // response's number it would still tell who gave this one.
        response.Number = null;
        response.UserId = null;
        response.Respondent = null;
        response.IpAddress = null;
        response.InvitationId = null;
        response.InvitationSeal = null;
        response.ResumeTokenHash = null;
        response.StatementAcceptedUtc = null;

        // The key the response is counted under names the person on an identified survey (u:{id} or i:{id}); left in
        // place, a later deadline completion would count it again and write their participation back.
        response.RespondentKey = null;

        // What the person's accommodation granted goes with the accommodation itself.
        response.Accommodation = null;
        response.Context = null;
        response.Variables.Clear();
        response.Properties.Clear();

        // What was typed in another system is plain text here, so no question type can tell what names the person.
        response.Transcript.Clear();

        return changed;
    }
}
