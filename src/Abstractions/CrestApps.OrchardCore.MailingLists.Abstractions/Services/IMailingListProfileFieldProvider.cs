using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.MailingLists.Services;

/// <summary>
/// Names the profile fields a feature fills on members (<c>MailingListMember.Fields</c>), so a list's provider can map
/// them to its own fields (such as Mailchimp merge fields) and the member page can name them.
/// </summary>
public interface IMailingListProfileFieldProvider
{
    /// <summary>
    /// Returns the fields the feature fills.
    /// </summary>
    /// <returns>The fields.</returns>
    IEnumerable<MailingListProfileField> GetFields();
}

/// <summary>
/// A profile field a feature fills on members.
/// </summary>
/// <param name="Name">The field's name, the key in <c>MailingListMember.Fields</c>.</param>
/// <param name="DisplayName">The name people see.</param>
public sealed record MailingListProfileField(string Name, LocalizedString DisplayName);
