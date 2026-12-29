using System.Security.Claims;
using CrestApps.OrchardCore.Accounts.Services;
using CrestApps.OrchardCore.Records;
using Microsoft.AspNetCore.Authorization;
using OrchardCore.ContentManagement;
using OrchardCore.Contents;

namespace CrestApps.OrchardCore.Expenses.Services;

/// <summary>
/// Whether a person may charge an expense to a customer, an agreement or a project: only to one that exists and that they
/// may view, and only to an account as a customer. A record that is missing and one that is hidden give the same answer.
/// Projects and agreements answer through their record sources; accounts are content items, so they answer through their
/// content type and the content permissions, as the account pickers do.
/// </summary>
public sealed class ExpenseReferenceAccess
{
    private readonly IRecordDirectory _records;
    private readonly IContentManager _contentManager;
    private readonly IAuthorizationService _authorizationService;
    private readonly IAccountContentTypeProvider _accountTypes;

    /// <summary>
    /// Initializes a new instance of the <see cref="ExpenseReferenceAccess"/> class.
    /// </summary>
    /// <param name="records">The record directory.</param>
    /// <param name="contentManager">The content manager.</param>
    /// <param name="authorizationService">The authorization service.</param>
    /// <param name="accountTypes">The account types, registered only when Accounts is on.</param>
    public ExpenseReferenceAccess(
        IRecordDirectory records,
        IContentManager contentManager,
        IAuthorizationService authorizationService,
        IEnumerable<IAccountContentTypeProvider> accountTypes)
    {
        _records = records;
        _contentManager = contentManager;
        _authorizationService = authorizationService;
        _accountTypes = accountTypes.LastOrDefault();
    }

    /// <summary>
    /// Determines whether a person may view a customer account.
    /// </summary>
    /// <param name="user">The person.</param>
    /// <param name="accountId">The account's content item id.</param>
    /// <returns><see langword="true"/> when the content item is an account the person may view.</returns>
    public async Task<bool> CanViewAccountAsync(ClaimsPrincipal user, string accountId)
        => user is not null
            && !string.IsNullOrEmpty(accountId)
            && _accountTypes is not null
            && await _contentManager.GetAsync(accountId, VersionOptions.Latest) is { } account
            && await _accountTypes.IsAccountTypeAsync(account.ContentType)
            && await _authorizationService.AuthorizeAsync(user, CommonPermissions.ViewContent, account);

    /// <summary>
    /// Determines whether a person may view a record of a kind with a record source, such as a project.
    /// </summary>
    /// <param name="user">The person.</param>
    /// <param name="kind">The kind of record.</param>
    /// <param name="id">The record's id.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns><see langword="true"/> when the kind has a source and the person may view the record.</returns>
    public async Task<bool> CanViewRecordAsync(ClaimsPrincipal user, string kind, string id, CancellationToken cancellationToken = default)
        => user is not null
            && !string.IsNullOrEmpty(id)
            && _records.GetSource(kind) is { } source
            && await source.CanViewAsync(user, id, cancellationToken);

    /// <summary>
    /// Gets the names of the accounts among some content items. An item that is no account isn't named.
    /// </summary>
    /// <param name="accountIds">The content item ids.</param>
    /// <returns>The names, by id.</returns>
    public async Task<IReadOnlyDictionary<string, string>> GetAccountNamesAsync(IReadOnlyCollection<string> accountIds)
    {
        var names = new Dictionary<string, string>(StringComparer.Ordinal);

        if (accountIds.Count == 0 || _accountTypes is null)
        {
            return names;
        }

        foreach (var account in await _contentManager.GetAsync(accountIds, VersionOptions.Latest))
        {
            if (await _accountTypes.IsAccountTypeAsync(account.ContentType))
            {
                names[account.ContentItemId] = account.DisplayText;
            }
        }

        return names;
    }
}
