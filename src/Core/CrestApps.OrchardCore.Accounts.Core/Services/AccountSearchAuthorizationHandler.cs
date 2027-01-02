using CrestApps.OrchardCore.Core.Security;
using Microsoft.AspNetCore.Authorization;
using OrchardCore.Contents;
using OrchardCore.Localization;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Accounts.Services;

/// <summary>
/// Lets whoever may list one of the account content types search accounts in pickers and tools. The right to list all content
/// does so too.
/// </summary>
public sealed class AccountSearchAuthorizationHandler : ListableContentTypesAuthorizationHandler
{
    /// <summary>
    /// The permission to search accounts. No role is given it: it follows from the rights to list content.
    /// </summary>
    public static readonly Permission SearchAccounts = new("SearchAccounts", LocalizationSource.Create<AccountSearchAuthorizationHandler>("Search accounts"), [CommonPermissions.ListContent]);

    private readonly IAccountContentTypeProvider _contentTypes;

    /// <summary>
    /// Initializes a new instance of the <see cref="AccountSearchAuthorizationHandler"/> class.
    /// </summary>
    /// <param name="contentTypes">The account content types.</param>
    /// <param name="authorizationService">The authorization service.</param>
    public AccountSearchAuthorizationHandler(
        IAccountContentTypeProvider contentTypes,
        Lazy<IAuthorizationService> authorizationService)
        : base(SearchAccounts, authorizationService)
    {
        _contentTypes = contentTypes;
    }

    /// <inheritdoc/>
    protected override async Task<IEnumerable<string>> GetContentTypesAsync()
        => (await _contentTypes.GetAccountTypesAsync()).Select(type => type.Name);
}
