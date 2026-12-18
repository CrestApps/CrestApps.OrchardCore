using System.Security.Claims;
using CrestApps.Core.AI.Extensions;
using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.AI.Access;
using CrestApps.OrchardCore.AI.Records;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Options;
using OrchardCore.Admin;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.AI.Agent.RecordTools.Access;

/// <summary>
/// Checks the read permission of the record kind a call names, and the permission to change it. Each module names the
/// permissions of its own kinds. A kind that is read only needs no more than the read permission: the tool changes
/// nothing and names the tool that does.
/// </summary>
internal sealed class WriteAIRecordKindPolicy : AIToolPermissionPolicy
{
    private readonly IOptions<AIRecordKindOptions> _options;

    /// <summary>
    /// Initializes a new instance of the <see cref="WriteAIRecordKindPolicy"/> class.
    /// </summary>
    /// <param name="authorizationService">The authorization service.</param>
    /// <param name="options">The record kinds of the enabled features.</param>
    public WriteAIRecordKindPolicy(
        IAuthorizationService authorizationService,
        IOptions<AIRecordKindOptions> options)
        : base(authorizationService)
    {
        _options = options;
    }

    /// <summary>
    /// Gets the permission to access the admin, which everybody who manages records has. The rule of the tool is the
    /// permission of the record kind; see <see cref="CanOfferAsync"/>.
    /// </summary>
    public override Permission Permission => AdminPermissions.AccessAdminPanel;

    /// <summary>
    /// Determines whether a user may pick the tool. The permission of one record kind is enough.
    /// </summary>
    /// <param name="user">The user.</param>
    /// <returns><see langword="true"/> when the user may pick the tool.</returns>
    public override async Task<bool> CanOfferAsync(ClaimsPrincipal user)
    {
        foreach (var kind in _options.Value.Kinds.Values.Where(kind => kind.CanWrite))
        {
            if (await IsAuthorizedAsync(user, kind))
            {
                return true;
            }
        }

        return false;
    }

    /// <inheritdoc/>
    public override async ValueTask<AIToolAccessDecision> AuthorizeAsync(AIToolAccessContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        context.Arguments.TryGetFirstString("kind", out var name);
        name = name?.Trim();

        // The tool answers a call without a known kind with the list of kinds, and touches no record.
        var isAllowed = !string.IsNullOrEmpty(name) && _options.Value.Kinds.TryGetValue(name, out var kind)
            ? await IsAuthorizedAsync(context.User, kind)
            : await CanOfferAsync(context.User);

        return isAllowed
            ? AIToolAccessDecision.Allow()
            : AIToolAccessDecision.Refuse();
    }

    private async Task<bool> IsAuthorizedAsync(ClaimsPrincipal user, AIRecordKind kind)
    {
        return await AuthorizationService.AuthorizeAsync(user, kind.EffectiveReadPermission) &&
            (!kind.CanWrite || await AuthorizationService.AuthorizeAsync(user, kind.Permission));
    }
}
