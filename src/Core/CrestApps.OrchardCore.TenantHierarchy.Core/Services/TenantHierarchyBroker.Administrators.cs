using CrestApps.OrchardCore.TenantHierarchy.Core.Telemetry;
using CrestApps.OrchardCore.TenantHierarchy.Models;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.Environment.Shell;

namespace CrestApps.OrchardCore.TenantHierarchy.Core.Services;

/// <summary>
/// The first local administrator of a child tenant.
/// </summary>
public sealed partial class TenantHierarchyBroker
{
    /// <inheritdoc/>
    public async Task<ChildAdministratorInvitation> InviteChildAdministratorAsync(string entryId, string email, CancellationToken cancellationToken = default)
    {
        EnsureParent();
        cancellationToken.ThrowIfCancellationRequested();

        var (entry, child) = await ResolveChildAsync(entryId);

        if (child is null)
        {
            return new ChildAdministratorInvitation { Result = NotFound() };
        }

        if (!child.IsRunning() || entry.Status != ChildTenantStatus.Ready)
        {
            return Refused(S["The administrator of a {0} can only be invited while it is running.", GetChildLabel()]);
        }

        var userId = entry.Administrator?.UserId;
        var invitation = await InScopeAsync(child, services => services.GetRequiredService<SiteAdministratorInvitations>().InviteAsync(userId, email));

        if (invitation is null)
        {
            return Refused(S["The {0} could not be reached. Try again later.", GetChildLabel()]);
        }

        return string.IsNullOrEmpty(invitation.Url)
            ? invitation
            : new ChildAdministratorInvitation
            {
                Result = invitation.Result,
                UserId = invitation.UserId,
                ExpiresUtc = invitation.ExpiresUtc,
                Url = $"{GetChildAddress(child).TrimEnd('/')}/{TenantHierarchyConstants.Routes.SiteAdministrator.Replace("{token}", invitation.Url, StringComparison.Ordinal)}",
            };

        static ChildAdministratorInvitation Refused(string error)
            => new() { Result = TenantHierarchyResult.Failure(error) };
    }

    /// <inheritdoc/>
    public async Task ReportAdministratorAcceptedAsync(string userId, CancellationToken cancellationToken = default)
    {
        EnsureChild();
        cancellationToken.ThrowIfCancellationRequested();

        if (ResolveParent() is not { } parent || !parent.IsRunning())
        {
            return;
        }

        var entryId = _shellSettings.GetHierarchyEntryId();
        var childTenantId = _shellSettings.TenantId;

        // The password is set already, so a parent that can't be told does not undo it: it hears of it with the next invitation.
        await InScopeAsync(parent, async services =>
        {
            var store = services.GetRequiredService<ChildTenantEntryStore>();
            var entry = await store.FindByEntryIdAsync(entryId);

            if (entry?.Administrator is not { AcceptedUtc: null } administrator ||
                !string.Equals(entry.TenantId, childTenantId, StringComparison.Ordinal) ||
                !string.Equals(administrator.UserId, userId, StringComparison.Ordinal))
            {
                return false;
            }

            administrator.AcceptedUtc = _clock.UtcNow;
            await store.SaveAsync(entry);
            await services.GetRequiredService<HierarchyAuditLog>().RecordAsync(new HierarchyAuditEvent
            {
                Name = HierarchyAuditEventNames.AdministratorAccepted,
                ChildEntryId = entry.EntryId,
                ChildDisplayName = entry.DisplayName,
                UserName = administrator.Email,
                Details = administrator.Email,
            });

            return true;
        });
    }
}
