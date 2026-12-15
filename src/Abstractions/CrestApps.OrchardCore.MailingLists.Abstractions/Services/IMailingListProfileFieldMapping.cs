using CrestApps.OrchardCore.MailingLists.Models;

namespace CrestApps.OrchardCore.MailingLists.Services;

/// <summary>
/// Says which profile fields a provider keeps for a given list, for a provider that maps them list by list, such as
/// Mailchimp, whose list card maps each field to a merge field. A provider that has it implements it next to
/// <see cref="IMailingListProvider"/>; one without it keeps every field when it has
/// <see cref="MailingListProviderCapabilities.MapsProfileFields"/>.
/// </summary>
public interface IMailingListProfileFieldMapping
{
    /// <summary>
    /// Returns whether the provider keeps a profile field of the list's members.
    /// </summary>
    /// <param name="list">The list.</param>
    /// <param name="fieldName">The field's name, such as <c>WelcomeCode</c>.</param>
    /// <returns><see langword="true"/> when the provider keeps the field.</returns>
    bool Maps(MailingList list, string fieldName);
}

/// <summary>
/// Reads whether a list's provider keeps a profile field.
/// </summary>
public static class MailingListProfileFieldMappingExtensions
{
    /// <summary>
    /// Returns whether the provider keeps a profile field of the list's members: it takes profile fields, and, when it
    /// maps them list by list, maps this one for the list.
    /// </summary>
    /// <param name="provider">The list's provider.</param>
    /// <param name="list">The list.</param>
    /// <param name="fieldName">The field's name.</param>
    /// <returns><see langword="true"/> when the provider keeps the field.</returns>
    public static bool MapsProfileField(this IMailingListProvider provider, MailingList list, string fieldName)
        => provider is not null
            && provider.Capabilities.HasFlag(MailingListProviderCapabilities.MapsProfileFields)
            && (provider is not IMailingListProfileFieldMapping mapping || mapping.Maps(list, fieldName));
}
