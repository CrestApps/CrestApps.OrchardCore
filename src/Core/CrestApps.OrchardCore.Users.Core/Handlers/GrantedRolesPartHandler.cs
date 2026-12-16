using System.Security.Claims;
using CrestApps.Core.Security;
using CrestApps.OrchardCore.Core.Handlers;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Handlers;
using OrchardCore.Users;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.Users.Core.Handlers;

/// <summary>
/// Guards a content part that names the roles a purchase grants, such as a membership product or a subscription plan,
/// on every save, not only in its editor: the content API, a content import, a restore and a recipe never run display
/// drivers. A signed-in user who may not assign roles to users can't add a role the item's latest stored version doesn't
/// already grant; the save fails validation and nothing is stored.
/// </summary>
/// <typeparam name="TPart">The part that names the roles.</typeparam>
public abstract class GrantedRolesPartHandler<TPart> : ProtectedPartHandlerBase<TPart, IReadOnlySet<string>>
    where TPart : ContentPart, new()
{
    // Authorization handlers may need the content manager, which needs this handler.
    private readonly Lazy<IAuthorizationService> _authorizationService;

    protected GrantedRolesPartHandler(
        ISession session,
        IHttpContextAccessor httpContextAccessor,
        IEnumerable<IUserAccessor> userAccessors,
        Lazy<IAuthorizationService> authorizationService,
        ILogger logger,
        IStringLocalizer stringLocalizer)
        : base(session, httpContextAccessor, userAccessors, logger, stringLocalizer)
    {
        _authorizationService = authorizationService;
    }

    /// <summary>
    /// Returns the roles the part grants.
    /// </summary>
    /// <param name="part">The part.</param>
    protected abstract IEnumerable<string> GetRoleNames(TPart part);

    /// <summary>
    /// Returns whether <paramref name="user"/> may choose the roles the part grants: by default, whether they may assign
    /// roles to users.
    /// </summary>
    /// <param name="user">The signed-in user saving the item.</param>
    protected virtual async Task<bool> CanChooseRolesAsync(ClaimsPrincipal user)
        => await _authorizationService.Value.AuthorizeAsync(user, UsersPermissions.AssignRoleToUsers);

    /// <inheritdoc />
    protected sealed override IReadOnlySet<string> GetValue(TPart part)
        => (GetRoleNames(part) ?? []).Where(role => !string.IsNullOrWhiteSpace(role)).Select(role => role.Trim()).ToHashSet(StringComparer.OrdinalIgnoreCase);

    /// <inheritdoc />
    protected sealed override async Task ValidateAsync(ValidateContentContext context, ClaimsPrincipal user)
    {
        if (GetValue(context.ContentItem) is not { Count: > 0 } roles)
        {
            return;
        }

        var stored = await GetStoredValueAsync(context.ContentItem);
        var added = roles.Where(role => stored?.Contains(role) != true).ToArray();

        if (added.Length == 0 || await CanChooseRolesAsync(user))
        {
            return;
        }

        context.Fail(S["Only someone who may assign roles to users can choose the roles this item grants: {0}.", string.Join(", ", added)], typeof(TPart).Name);
    }
}
