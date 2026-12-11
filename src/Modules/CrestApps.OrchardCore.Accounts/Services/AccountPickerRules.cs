using System.Security.Claims;
using System.Text.Json.Nodes;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Metadata;
using OrchardCore.ContentManagement.Metadata.Models;
using OrchardCore.Contents;
using OrchardCore.Lists.Models;
using Microsoft.AspNetCore.Authorization;

namespace CrestApps.OrchardCore.Accounts.Services;

/// <summary>
/// The rules of the account picker, which places a record that can belong to an account (such as a contact) in an
/// account, moves it to another one, or takes it out: only a type an account can hold is placed, a record kept in a list
/// that is not an account belongs to that list and is left alone, the record is placed only in an account its editor may
/// see, and the picker writes the same <see cref="ContainedPart"/> Orchard Core's list part uses. The picker's editor and
/// the AI tool both call it.
/// </summary>
internal sealed class AccountPickerRules
{
    private readonly IContentDefinitionManager _contentDefinitionManager;
    private readonly IAccountContentTypeProvider _accountContentTypeProvider;
    private readonly IContentManager _contentManager;
    private readonly IAuthorizationService _authorizationService;

    private readonly Dictionary<string, ContentTypeDefinition> _definitions = new(StringComparer.Ordinal);

    /// <summary>
    /// Initializes a new instance of the <see cref="AccountPickerRules"/> class.
    /// </summary>
    /// <param name="contentDefinitionManager">The content definition manager.</param>
    /// <param name="accountContentTypeProvider">The provider that tells which types can belong to an account.</param>
    /// <param name="contentManager">The content manager.</param>
    /// <param name="authorizationService">The authorization service.</param>
    public AccountPickerRules(
        IContentDefinitionManager contentDefinitionManager,
        IAccountContentTypeProvider accountContentTypeProvider,
        IContentManager contentManager,
        IAuthorizationService authorizationService)
    {
        _contentDefinitionManager = contentDefinitionManager;
        _accountContentTypeProvider = accountContentTypeProvider;
        _contentManager = contentManager;
        _authorizationService = authorizationService;
    }

    /// <summary>
    /// Gets the account a record is kept in, from its <see cref="ContainedPart"/>.
    /// </summary>
    /// <param name="contentItem">The record.</param>
    /// <returns>The id and type of the list it is kept in, which may not be an account, or nulls.</returns>
    public static (string AccountId, string AccountType) GetContainer(ContentItem contentItem)
        => contentItem is not null && contentItem.TryGet<ContainedPart>(out var contained) && !string.IsNullOrEmpty(contained.ListContentItemId)
            ? (contained.ListContentItemId, contained.ListContentType)
            : (null, null);

    /// <summary>
    /// Determines whether records of a content type can belong to an account, and the site has an account type to hold
    /// them, so the picker is shown.
    /// </summary>
    /// <param name="contentType">The record's content type.</param>
    /// <returns><see langword="true"/> when the picker applies to the type.</returns>
    public async Task<bool> AppliesToAsync(string contentType)
        => _accountContentTypeProvider.IsAccountChildType(await GetDefinitionAsync(contentType)) &&
            (await _contentDefinitionManager.ListTypeDefinitionsAsync()).Any(AccountRecordKinds.IsAccount);

    /// <summary>
    /// Determines whether a content type is an account type.
    /// </summary>
    /// <param name="contentType">The content type.</param>
    /// <returns><see langword="true"/> when it is.</returns>
    public async Task<bool> IsAccountTypeAsync(string contentType)
        => AccountRecordKinds.IsAccount(await GetDefinitionAsync(contentType));

    /// <summary>
    /// Determines whether a record is kept in a list that is not an account, which the picker leaves alone.
    /// </summary>
    /// <param name="accountType">The type of the list the record is kept in, from <see cref="GetContainer"/>.</param>
    /// <returns><see langword="true"/> when the record belongs to another kind of list.</returns>
    public async Task<bool> IsHeldByAnotherListAsync(string accountType)
        => !string.IsNullOrEmpty(accountType) && !await IsAccountTypeAsync(accountType);

    /// <summary>
    /// Finds the latest version of an account a user may see, which is where the picker may place a record: the same
    /// accounts the picker's search offers.
    /// </summary>
    /// <param name="accountId">The account's content item id.</param>
    /// <param name="user">The user placing the record.</param>
    /// <returns>The account, or <see langword="null"/> when there is none the user may see.</returns>
    public async Task<ContentItem> FindAccountAsync(string accountId, ClaimsPrincipal user)
    {
        var account = string.IsNullOrWhiteSpace(accountId) ? null : await _contentManager.GetAsync(accountId.Trim(), VersionOptions.Latest);

        return account is not null &&
            await IsAccountTypeAsync(account.ContentType) &&
            user is not null &&
            await _authorizationService.AuthorizeAsync(user, CommonPermissions.ViewContent, account)
                ? account
                : null;
    }

    /// <summary>
    /// Places a record in an account, at the top of it when it moves from another one.
    /// </summary>
    /// <param name="contentItem">The record.</param>
    /// <param name="account">The account.</param>
    public static void Place(ContentItem contentItem, ContentItem account)
    {
        ArgumentNullException.ThrowIfNull(contentItem);
        ArgumentNullException.ThrowIfNull(account);

        contentItem.Alter<ContainedPart>(part =>
        {
            if (!string.Equals(part.ListContentItemId, account.ContentItemId, StringComparison.Ordinal))
            {
                part.Order = 0;
            }

            part.ListContentItemId = account.ContentItemId;
            part.ListContentType = account.ContentType;
        });
    }

    /// <summary>
    /// Takes a record out of its account.
    /// </summary>
    /// <param name="contentItem">The record.</param>
    public static void Remove(ContentItem contentItem)
    {
        ArgumentNullException.ThrowIfNull(contentItem);

        if (contentItem.Has<ContainedPart>())
        {
            ((JsonObject)contentItem.Content).Remove(nameof(ContainedPart));
        }
    }

    private async Task<ContentTypeDefinition> GetDefinitionAsync(string contentType)
    {
        if (string.IsNullOrEmpty(contentType))
        {
            return null;
        }

        if (!_definitions.TryGetValue(contentType, out var definition))
        {
            definition = await _contentDefinitionManager.GetTypeDefinitionAsync(contentType);
            _definitions[contentType] = definition;
        }

        return definition;
    }
}
