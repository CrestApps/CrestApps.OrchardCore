using System.Security.Claims;
using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.AI.Access;
using CrestApps.OrchardCore.BusinessHours;
using CrestApps.OrchardCore.ContactCenter.Core;
using Microsoft.AspNetCore.Authorization;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.ContactCenter.AI.Access;

/// <summary>
/// Checks the permission of the admin page that deletes the kind of record a call names: queues, entry points,
/// business-hours calendars and voice media clips each have their own.
/// </summary>
internal sealed class DeleteContactCenterRecordPolicy : AIToolPermissionPolicy
{
    private static readonly Dictionary<string, Permission> _permissions = new(StringComparer.OrdinalIgnoreCase)
    {
        ["queue"] = ContactCenterPermissions.ManageQueues,
        ["entryPoint"] = ContactCenterPermissions.ManageQueues,
        ["businessHoursCalendar"] = BusinessHoursPermissions.ManageBusinessHoursSchedules,
        ["voiceMedia"] = ContactCenterPermissions.ManageVoiceMedia,
    };

    /// <summary>
    /// Initializes a new instance of the <see cref="DeleteContactCenterRecordPolicy"/> class.
    /// </summary>
    /// <param name="authorizationService">The authorization service.</param>
    public DeleteContactCenterRecordPolicy(IAuthorizationService authorizationService)
        : base(authorizationService)
    {
    }

    /// <inheritdoc/>
    public override Permission Permission => ContactCenterPermissions.ManageQueues;

    /// <summary>
    /// Determines whether a user may pick the tool: they may delete at least one of the kinds.
    /// </summary>
    /// <param name="user">The user.</param>
    /// <returns><see langword="true"/> when the user may pick the tool.</returns>
    public override async Task<bool> CanOfferAsync(ClaimsPrincipal user)
    {
        foreach (var permission in _permissions.Values.Distinct())
        {
            if (await AuthorizationService.AuthorizeAsync(user, permission))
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

        var kind = new ContactCenterToolArguments(context.Arguments).GetString("kind");

        if (kind is null || !_permissions.TryGetValue(kind, out var permission))
        {
            return AIToolAccessDecision.Refuse($"The kind argument must be one of {string.Join(", ", _permissions.Keys)}.");
        }

        return await AuthorizationService.AuthorizeAsync(context.User, permission)
            ? AIToolAccessDecision.Allow()
            : AIToolAccessDecision.Refuse($"The current user may not delete records of the kind '{kind}'.");
    }
}
