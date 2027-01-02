using System.Security.Claims;
using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.AI.Access;
using CrestApps.OrchardCore.AI.Core;
using Microsoft.AspNetCore.Authorization;
using OrchardCore.Contents;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Omnichannel.Managements.AI.Access;

/// <summary>
/// Checks who may list the leads, opportunities, contacts or accounts, as the content list does: somebody who may list a
/// content type of the kind and view its records, or their own.
/// </summary>
internal sealed class ListCrmRecordsPolicy : AIToolPermissionPolicy
{
    private readonly CrmRecordTypes _types;

    /// <summary>
    /// Initializes a new instance of the <see cref="ListCrmRecordsPolicy"/> class.
    /// </summary>
    /// <param name="authorizationService">The authorization service.</param>
    /// <param name="types">The CRM's content types.</param>
    public ListCrmRecordsPolicy(
        IAuthorizationService authorizationService,
        CrmRecordTypes types)
        : base(authorizationService)
    {
        _types = types;
    }

    /// <inheritdoc/>
    public override Permission Permission => CommonPermissions.ListContent;

    /// <inheritdoc/>
    public override async Task<bool> CanOfferAsync(ClaimsPrincipal user)
    {
        foreach (var kind in CrmRecordTypes.Kinds)
        {
            if (await MayListAsync(user, kind))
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

        var kind = AIModuleTools.ReadString(context.Arguments, "kind")?.ToLowerInvariant();

        return !CrmRecordTypes.Kinds.Contains(kind)
            ? AIToolAccessDecision.Refuse($"The kind argument must be one of {string.Join(", ", CrmRecordTypes.Kinds)}.")
            : await MayListAsync(context.User, kind)
                ? AIToolAccessDecision.Allow()
                : AIToolAccessDecision.Refuse($"The current user may not list records of the kind {kind}.");
    }

    private async Task<bool> MayListAsync(ClaimsPrincipal user, string kind)
    {
        var (all, own) = await _types.GetListedAsync(user, kind);

        return all.Length > 0 || own.Length > 0;
    }
}
