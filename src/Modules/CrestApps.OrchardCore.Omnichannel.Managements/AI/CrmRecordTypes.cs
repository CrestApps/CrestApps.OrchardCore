using System.Security.Claims;
using CrestApps.OrchardCore.Omnichannel.Managements.Services;
using Microsoft.AspNetCore.Authorization;
using OrchardCore.Contents;

namespace CrestApps.OrchardCore.Omnichannel.Managements.AI;

/// <summary>
/// The kinds of CRM record the tools take, the content types of each, and which of them a user may list.
/// </summary>
internal sealed class CrmRecordTypes
{
    /// <summary>
    /// People who showed interest and are not customers yet.
    /// </summary>
    public const string Lead = "lead";

    /// <summary>
    /// A deal that may be won.
    /// </summary>
    public const string Opportunity = "opportunity";

    /// <summary>
    /// People at a customer.
    /// </summary>
    public const string Contact = "contact";

    /// <summary>
    /// The companies.
    /// </summary>
    public const string Account = "account";

    private readonly OmnichannelContentTypeProvider _types;
    private readonly IAuthorizationService _authorizationService;

    /// <summary>
    /// Initializes a new instance of the <see cref="CrmRecordTypes"/> class.
    /// </summary>
    /// <param name="types">The content types of the CRM.</param>
    /// <param name="authorizationService">The authorization service.</param>
    public CrmRecordTypes(
        OmnichannelContentTypeProvider types,
        IAuthorizationService authorizationService)
    {
        _types = types;
        _authorizationService = authorizationService;
    }

    /// <summary>
    /// Gets every kind.
    /// </summary>
    public static IReadOnlyList<string> Kinds { get; } = [Lead, Opportunity, Contact, Account];

    /// <summary>
    /// Gets the content types of a kind.
    /// </summary>
    /// <param name="kind">The kind.</param>
    /// <returns>The names of the types, or <see langword="null"/> when there is no such kind.</returns>
    public async Task<IReadOnlyCollection<string>> GetAsync(string kind)
        => kind switch
        {
            Lead => await _types.GetLeadContentTypesAsync(),
            Opportunity => await _types.GetOpportunityContentTypesAsync(),
            Contact => await _types.GetContactKindContentTypesAsync(),
            Account => await _types.GetAccountContentTypesAsync(),
            _ => null,
        };

    /// <summary>
    /// Gets the kind of a content type.
    /// </summary>
    /// <param name="contentType">The content type.</param>
    /// <returns>The kind, or <see langword="null"/> when it isn't a type of the CRM.</returns>
    public async Task<string> FindKindAsync(string contentType)
    {
        foreach (var kind in Kinds)
        {
            if ((await GetAsync(kind)).Contains(contentType))
            {
                return kind;
            }
        }

        return null;
    }

    /// <summary>
    /// Gets the types of a kind whose list a user may see, as the content list shows them: everyone's records, or only
    /// the ones they own.
    /// </summary>
    /// <param name="user">The user.</param>
    /// <param name="kind">The kind.</param>
    /// <returns>The types of which they see every record, and those of which they see their own.</returns>
    public async Task<(string[] All, string[] Own)> GetListedAsync(ClaimsPrincipal user, string kind)
    {
        var all = new List<string>();
        var own = new List<string>();
        var userId = user?.FindFirstValue(ClaimTypes.NameIdentifier);

        foreach (var type in await GetAsync(kind) ?? [])
        {
            if (!await _authorizationService.AuthorizeContentTypeAsync(user, CommonPermissions.ListContent, type, userId))
            {
                continue;
            }

            if (await _authorizationService.AuthorizeContentTypeAsync(user, CommonPermissions.ViewContent, type, owner: null))
            {
                all.Add(type);
            }
            else if (!string.IsNullOrEmpty(userId) && await _authorizationService.AuthorizeContentTypeAsync(user, CommonPermissions.ViewContent, type, userId))
            {
                own.Add(type);
            }
        }

        return ([.. all], [.. own]);
    }
}
