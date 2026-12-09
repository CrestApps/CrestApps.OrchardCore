using CrestApps.OrchardCore.Emails;
using CrestApps.OrchardCore.MailingLists.Models;
using CrestApps.OrchardCore.MailingLists.Services;

namespace CrestApps.OrchardCore.MailingLists.Core.Services;

/// <summary>
/// An admin adds a person to a list by hand, vouching that they hold the person's consent: the person is subscribed at
/// once, without any e-mail or welcome offer, and the admin and where the person agreed are kept as the evidence of
/// consent. An address that left the list is refused: only a new sign-up of the person brings it back. The member page's
/// form and the AI tool both add members this way.
/// </summary>
public static class MailingListAdminAdditions
{
    /// <summary>
    /// The most characters the note of where the person agreed keeps.
    /// </summary>
    public const int MaxConsentNoteLength = MailingListMemberChanges.MaxConsentFormLength;

    /// <summary>
    /// Checks what an admin entered before the person is added.
    /// </summary>
    /// <param name="email">The address.</param>
    /// <param name="consentConfirmed">Whether the admin confirmed they hold the person's consent to receive the list.</param>
    /// <param name="consentNote">Where the person gave their consent, such as "signed up on paper at the trade fair".</param>
    /// <returns>What is wrong, or <see langword="null"/> when the person can be added.</returns>
    public static MailingListAdminAdditionProblem? Check(string email, bool consentConfirmed, string consentNote)
    {
        if (!EmailAddresses.IsValid(email))
        {
            return MailingListAdminAdditionProblem.InvalidEmail;
        }

        if (!consentConfirmed)
        {
            return MailingListAdminAdditionProblem.ConsentNotConfirmed;
        }

        if (string.IsNullOrWhiteSpace(consentNote))
        {
            return MailingListAdminAdditionProblem.MissingConsentNote;
        }

        return consentNote.Trim().Length > MaxConsentNoteLength
            ? MailingListAdminAdditionProblem.ConsentNoteTooLong
            : null;
    }

    /// <summary>
    /// Builds the sign-up of a person an admin adds: subscribed, silent, with the admin as the source and the evidence's author.
    /// </summary>
    /// <param name="listId">The list's id.</param>
    /// <param name="email">The address.</param>
    /// <param name="name">The person's name, or <see langword="null"/>.</param>
    /// <param name="consentNote">Where the person gave their consent.</param>
    /// <param name="adminUserId">The id of the admin who vouches for the consent.</param>
    /// <returns>The request to give <see cref="IMailingListMemberService.SubscribeAsync"/>.</returns>
    public static MailingListSubscribeRequest CreateRequest(string listId, string email, string name, string consentNote, string adminUserId)
        => new()
        {
            ListId = listId,
            Email = email,
            Name = string.IsNullOrWhiteSpace(name) ? null : name.Trim(),
            Source = MailingListMemberSources.Admin,
            SourceId = adminUserId,
            AddedByUserId = adminUserId,
            ConsentForm = consentNote?.Trim(),
            Silent = true,
            Status = MailingListMemberStatus.Subscribed,
        };
}

/// <summary>
/// Why an admin's addition of a person can't be made.
/// </summary>
public enum MailingListAdminAdditionProblem
{
    /// <summary>
    /// The address is not one valid e-mail address.
    /// </summary>
    InvalidEmail,

    /// <summary>
    /// The admin did not confirm that they hold the person's consent.
    /// </summary>
    ConsentNotConfirmed,

    /// <summary>
    /// The admin did not say where the person gave their consent.
    /// </summary>
    MissingConsentNote,

    /// <summary>
    /// The note of where the person gave their consent is longer than <see cref="MailingListAdminAdditions.MaxConsentNoteLength"/>.
    /// </summary>
    ConsentNoteTooLong,
}
