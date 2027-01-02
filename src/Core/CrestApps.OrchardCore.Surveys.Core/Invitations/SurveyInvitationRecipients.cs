using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.Surveys.Core.Services;
using CrestApps.OrchardCore.Surveys.Models;

namespace CrestApps.OrchardCore.Surveys.Core.Invitations;

/// <summary>
/// Finds the invitation of a list a recipient already has for a reference.
/// </summary>
internal static class SurveyInvitationRecipients
{
    public static async Task<SurveyInvitation> FindAsync(SurveyInvitationStore store, string collectorId, string userId, PartyRef? recipient, string email, string reference, CancellationToken cancellationToken = default)
    {
        var wanted = string.IsNullOrEmpty(reference) ? null : reference;

        bool IsForReference(SurveyInvitation invitation)
            => string.Equals(SurveyInvitationDetails.Of(invitation).Reference, wanted, StringComparison.Ordinal);

        // Read by the index, one kind of recipient at a time, so a bulk invite doesn't read the whole collector for each
        // recipient. The user is matched first, then the recipient, then (with neither) the e-mail address.
        if (!string.IsNullOrEmpty(userId))
        {
            var byUser = (await store.ListForRecipientAsync(collectorId, userId, null, null, cancellationToken))
                .FirstOrDefault(invitation => string.Equals(invitation.UserId, userId, StringComparison.Ordinal) && IsForReference(invitation));

            if (byUser is not null)
            {
                return byUser;
            }
        }

        if (recipient is not null)
        {
            var byRecipient = (await store.ListForRecipientAsync(collectorId, null, recipient.Value.ToString(), null, cancellationToken))
                .FirstOrDefault(invitation => invitation.Recipient == recipient && IsForReference(invitation));

            if (byRecipient is not null)
            {
                return byRecipient;
            }
        }

        if (email is null || !string.IsNullOrEmpty(userId) || recipient is not null)
        {
            return null;
        }

        return (await store.ListForRecipientAsync(collectorId, null, null, email, cancellationToken))
            .FirstOrDefault(invitation => string.Equals(invitation.Email, email, StringComparison.OrdinalIgnoreCase) && IsForReference(invitation));
    }
}
