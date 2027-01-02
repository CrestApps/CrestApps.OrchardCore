using CrestApps.OrchardCore.Core.Security;
using Microsoft.AspNetCore.Authorization;
using OrchardCore.Contents;
using OrchardCore.Localization;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Omnichannel.Core.Services;

/// <summary>
/// Lets whoever may list one of the contact content types search contacts in pickers and tools. The right to list all content
/// does so too.
/// </summary>
public sealed class ContactSearchAuthorizationHandler : ListableContentTypesAuthorizationHandler
{
    /// <summary>
    /// The permission to search contacts. No role is given it: it follows from the rights to list content.
    /// </summary>
    public static readonly Permission SearchContacts = new("SearchContacts", LocalizationSource.Create<ContactSearchAuthorizationHandler>("Search contacts"), [CommonPermissions.ListContent]);

    private readonly IOmnichannelContactTypeProvider _contentTypes;

    /// <summary>
    /// Initializes a new instance of the <see cref="ContactSearchAuthorizationHandler"/> class.
    /// </summary>
    /// <param name="contentTypes">The contact content types.</param>
    /// <param name="authorizationService">The authorization service.</param>
    public ContactSearchAuthorizationHandler(
        IOmnichannelContactTypeProvider contentTypes,
        Lazy<IAuthorizationService> authorizationService)
        : base(SearchContacts, authorizationService)
    {
        _contentTypes = contentTypes;
    }

    /// <inheritdoc/>
    protected override async Task<IEnumerable<string>> GetContentTypesAsync()
        => await _contentTypes.GetContactContentTypesAsync();
}
