using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.Consent.Core.Services;

/// <summary>
/// Names what a contact is for, so every page that shows or asks for a purpose uses the same words.
/// </summary>
public sealed class ConsentPurposeNames
{
    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="ConsentPurposeNames"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public ConsentPurposeNames(IStringLocalizer<ConsentPurposeNames> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <summary>
    /// Returns the name of a purpose.
    /// </summary>
    /// <param name="purpose">The purpose, one of <see cref="ConsentPurposes"/>.</param>
    /// <returns>The name, or the purpose itself when it isn't a known one.</returns>
    public string Describe(string purpose)
        => purpose switch
        {
            ConsentPurposes.Marketing => S["Marketing"],
            ConsentPurposes.Informational => S["Information"],
            ConsentPurposes.Transactional => S["Service messages"],
            ConsentPurposes.RequestedCallback => S["A callback the person asked for"],
            ConsentPurposes.ConversationReply => S["An answer in a conversation"],
            ConsentPurposes.SecurityCode => S["A sign-in or security code"],
            ConsentPurposes.ServiceTransfer => S["A transfer of a call"],
            ConsentPurposes.ComplianceReply => S["A confirmation the law asks for"],
            _ => purpose,
        };
}
