using System.ComponentModel.DataAnnotations;
using CrestApps.OrchardCore.MailingLists.Mailchimp.Models;
using CrestApps.OrchardCore.MailingLists.Models;
using CrestApps.OrchardCore.MailingLists.Services;
using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.MailingLists.Mailchimp.Services;

/// <summary>
/// Checks the Mailchimp settings of a list kept in Mailchimp: the audience id and the merge fields the member profile
/// fields go to. An empty audience id means the list is not linked yet, and an empty merge field means the field isn't sent.
/// </summary>
internal sealed class MailchimpMailingListSettingsValidator : IMailingListSettingsValidator
{
    internal readonly IStringLocalizer S;

    public MailchimpMailingListSettingsValidator(IStringLocalizer<MailchimpMailingListSettingsValidator> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public Task<IReadOnlyList<ValidationResult>> ValidateAsync(MailingList list, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(list);

        var errors = new List<ValidationResult>();

        if (!list.IsMailchimpList())
        {
            return Task.FromResult<IReadOnlyList<ValidationResult>>(errors);
        }

        var settings = list.GetMailchimpSettings();

        if (!string.IsNullOrEmpty(settings.AudienceId) && !MailchimpListSettingsExtensions.IsValidAudienceId(settings.AudienceId))
        {
            errors.Add(new ValidationResult(S["Enter the audience ID as Mailchimp shows it ('Audience' > 'Settings' > 'Audience name and defaults'), letters and digits only."], [nameof(MailchimpListSettings.AudienceId)]));
        }

        foreach (var (field, tag) in settings.MergeFields ?? [])
        {
            if (!string.IsNullOrEmpty(tag) && !MailchimpListSettingsExtensions.IsValidMergeTag(tag))
            {
                errors.Add(new ValidationResult(S["The merge field of {0} has up to 10 capital letters, digits and underscores, such as OFFER.", field], [nameof(MailchimpListSettings.MergeFields)]));
            }
        }

        return Task.FromResult<IReadOnlyList<ValidationResult>>(errors);
    }
}
