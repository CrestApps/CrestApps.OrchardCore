using System.Security.Cryptography;
using CrestApps.OrchardCore.TenantHierarchy.Core.Guards;
using CrestApps.OrchardCore.TenantHierarchy.Core.Provisioning;
using CrestApps.OrchardCore.TenantHierarchy.Core.Telemetry;
using CrestApps.OrchardCore.TenantHierarchy.Models;
using CrestApps.OrchardCore.TenantHierarchy.Services;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using OrchardCore.Abstractions.Setup;
using OrchardCore.BackgroundTasks;
using OrchardCore.Environment.Extensions.Features;
using OrchardCore.Environment.Shell;
using OrchardCore.Environment.Shell.Models;
using OrchardCore.Environment.Shell.Removing;
using OrchardCore.Environment.Shell.Scope;
using OrchardCore.Modules;
using OrchardCore.Security.Services;
using OrchardCore.Settings;
using OrchardCore.Setup.Services;
using OrchardCore.Users;
using OrchardCore.Users.Indexes;
using OrchardCore.Users.Models;
using YesSql;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.TenantHierarchy.Core.Services;

public sealed partial class TenantHierarchyBroker
{
    /// <inheritdoc/>
    public Task<string> GetParentAddressAsync()
    {
        EnsureChild();

        var parent = ResolveParent();

        return Task.FromResult(parent is null
            ? null
            : TenantHierarchyUrls.GetBaseAddress(parent, GetScheme()));
    }

    /// <inheritdoc/>
    public async Task<DelegatedAccessRedemption> RedeemCodeAsync(string code, string codeVerifier)
    {
        EnsureChild();

        if (string.IsNullOrEmpty(code) || string.IsNullOrEmpty(codeVerifier))
        {
            return null;
        }

        var parent = ResolveParent();

        if (parent is null || !parent.IsRunning())
        {
            return null;
        }

        var codeHash = DelegatedAccessTokens.Hash(code);
        var childTenantId = _shellSettings.TenantId;
        var ipAddress = _httpContextAccessor.HttpContext?.Connection.RemoteIpAddress?.ToString();
        var scheme = GetScheme();

        return await InScopeAsync(parent, async services =>
        {
            var codes = services.GetRequiredService<DelegatedAccessCodeStore>();
            var record = await codes.FindByHashAsync(codeHash);
            var now = _clock.UtcNow;

            if (record is null || record.Redeemed || record.ExpiresUtc < now ||
                !string.Equals(record.ChildTenantId, childTenantId, StringComparison.Ordinal))
            {
                return null;
            }

            var verified = DelegatedAccessTokens.VerifyCodeChallenge(codeVerifier, record.CodeChallenge);

            try
            {
                // A code is burned by the first attempt, even a failed one, so a verifier cannot be guessed.
                await codes.MarkRedeemedAsync(record);
            }
            catch (ConcurrencyException)
            {
                return null;
            }

            if (!verified)
            {
                return null;
            }

            var entry = await services.GetRequiredService<ChildTenantEntryStore>().FindByEntryIdAsync(record.ChildEntryId);

            if (entry is null || entry.Status != ChildTenantStatus.Ready ||
                !string.Equals(entry.TenantId, childTenantId, StringComparison.Ordinal))
            {
                return null;
            }

            var user = await FindParentUserAsync(services, record.ParentUserId);

            if (user is null || !user.IsEnabled)
            {
                return null;
            }

            var grants = await services.GetRequiredService<AccessGrantStore>().ListForPrincipalAsync(user.UserId, user.RoleNames);
            var roles = AccessGrantResolver.ResolveChildRoles(grants, entry.EntryId);

            if (roles.Length == 0)
            {
                return null;
            }

            var policy = parent.GetParentPolicy();
            var sessionId = DelegatedAccessTokens.CreateToken();
            var session = new DelegatedAccessSession
            {
                SessionHash = DelegatedAccessTokens.Hash(sessionId),
                ChildEntryId = entry.EntryId,
                ChildTenantId = childTenantId,
                ParentUserId = user.UserId,
                ParentUserName = user.UserName,
                ParentSessionId = record.ParentSessionId,
                SecurityStamp = user.SecurityStamp,
                AuthenticationMethods = record.AuthenticationMethods ?? [],
                IpAddress = ipAddress,
                CreatedUtc = now,
                LastSeenUtc = now,
            };

            await services.GetRequiredService<DelegatedAccessSessionStore>().SaveAsync(session);
            await services.GetRequiredService<HierarchyAuditLog>().RecordAsync(new HierarchyAuditEvent
            {
                Name = HierarchyAuditEventNames.Entered,
                ChildEntryId = entry.EntryId,
                ChildDisplayName = entry.DisplayName,
                UserId = user.UserId,
                UserName = user.UserName,
                IpAddress = ipAddress,
                SessionReference = DelegatedAccessTokens.GetReference(session.SessionHash),
                AuthenticationMethods = session.AuthenticationMethods,
                Details = string.Join(", ", roles),
            });

            await services.GetRequiredService<TenantSwitcherPreferenceStore>().AddRecentAsync(user.UserId, entry.EntryId);

            if (_logger.IsEnabled(LogLevel.Information))
            {
                _logger.LogInformation(
                    "Child tenant '{ChildTenant}' ({ChildTenantId}) redeemed a delegated access code of parent tenant '{ParentTenant}' ({ParentTenantId}) for user '{ParentUserId}'.",
                    _shellSettings.Name,
                    childTenantId,
                    parent.Name,
                    parent.TenantId,
                    user.UserId);
            }

            return new DelegatedAccessRedemption
            {
                ParentTenantId = parent.TenantId,
                ParentDisplayName = parent.GetHierarchyDisplayName(),
                ParentSlug = parent.GetHierarchySlug(),
                ParentAddress = TenantHierarchyUrls.GetBaseAddress(parent, scheme),
                ChildLabel = policy.Labels?.Child,
                SwitcherMode = policy.SwitcherMode,
                ParentUserId = user.UserId,
                ParentUserName = user.UserName,
                Email = user.Email,
                ChildRoles = roles,
                RolesVersion = DelegatedAccessTokens.ComputeRolesVersion(roles),
                SessionId = sessionId,
                AuthenticationMethods = session.AuthenticationMethods,
                ValidationInterval = policy.SessionValidationInterval,
            };
        });
    }

    /// <inheritdoc/>
    public async Task<DelegatedSessionValidation> ValidateSessionAsync(string sessionId)
    {
        EnsureChild();

        if (string.IsNullOrEmpty(sessionId))
        {
            return DelegatedSessionValidation.Inactive;
        }

        var parent = ResolveParent();

        if (parent is null || !parent.IsRunning())
        {
            return DelegatedSessionValidation.Inactive;
        }

        var sessionHash = DelegatedAccessTokens.Hash(sessionId);
        var childTenantId = _shellSettings.TenantId;

        return await InScopeAsync(parent, async services =>
        {
            var sessions = services.GetRequiredService<DelegatedAccessSessionStore>();
            var session = await sessions.FindByHashAsync(sessionHash);

            if (session is null || !string.Equals(session.ChildTenantId, childTenantId, StringComparison.Ordinal))
            {
                return DelegatedSessionValidation.Inactive;
            }

            var now = _clock.UtcNow;
            var entry = await services.GetRequiredService<ChildTenantEntryStore>().FindByEntryIdAsync(session.ChildEntryId);
            var childIsReady = entry is not null &&
                entry.Status == ChildTenantStatus.Ready &&
                string.Equals(entry.TenantId, childTenantId, StringComparison.Ordinal);

            var user = await FindParentUserAsync(services, session.ParentUserId);
            var roles = Array.Empty<string>();

            if (user is not null && childIsReady)
            {
                var grants = await services.GetRequiredService<AccessGrantStore>().ListForPrincipalAsync(user.UserId, user.RoleNames);
                roles = AccessGrantResolver.ResolveChildRoles(grants, entry.EntryId);
            }

            var reason = DelegatedSessionRules.GetEndReason(
                session,
                parent.GetParentPolicy(),
                now,
                user?.IsEnabled == true,
                user?.SecurityStamp,
                childIsReady,
                roles);

            if (reason is not null)
            {
                if (!session.EndedUtc.HasValue)
                {
                    await EndSessionAsync(services, session, entry, reason);
                }

                return DelegatedSessionValidation.Inactive;
            }

            session.LastSeenUtc = now;
            await sessions.SaveAsync(session);

            return new DelegatedSessionValidation
            {
                IsActive = true,
                ChildRoles = roles,
                RolesVersion = DelegatedAccessTokens.ComputeRolesVersion(roles),
            };
        }) ?? DelegatedSessionValidation.Inactive;
    }

    /// <inheritdoc/>
    public async Task EndSessionAsync(string sessionId, string reason)
    {
        EnsureChild();

        if (string.IsNullOrEmpty(sessionId))
        {
            return;
        }

        var parent = ResolveParent();

        if (parent is null || !parent.IsRunning())
        {
            return;
        }

        var sessionHash = DelegatedAccessTokens.Hash(sessionId);
        var childTenantId = _shellSettings.TenantId;

        await InScopeAsync(parent, async services =>
        {
            var session = await services.GetRequiredService<DelegatedAccessSessionStore>().FindByHashAsync(sessionHash);

            if (session is null || session.EndedUtc.HasValue || !string.Equals(session.ChildTenantId, childTenantId, StringComparison.Ordinal))
            {
                return false;
            }

            var entry = await services.GetRequiredService<ChildTenantEntryStore>().FindByEntryIdAsync(session.ChildEntryId);
            await EndSessionAsync(services, session, entry, reason ?? DelegatedSessionRules.ChildSignOut);

            return true;
        });
    }

    private async Task EndSessionAsync(IServiceProvider services, DelegatedAccessSession session, ChildTenantEntry entry, string reason)
    {
        session.EndedUtc = _clock.UtcNow;
        session.EndReason = reason;
        await services.GetRequiredService<DelegatedAccessSessionStore>().SaveAsync(session);
        await services.GetRequiredService<HierarchyAuditLog>().RecordAsync(new HierarchyAuditEvent
        {
            Name = HierarchyAuditEventNames.SessionEnded,
            ChildEntryId = session.ChildEntryId,
            ChildDisplayName = entry?.DisplayName,
            UserId = session.ParentUserId,
            UserName = session.ParentUserName,
            SessionReference = DelegatedAccessTokens.GetReference(session.SessionHash),
            Details = reason,
        });
    }

    private static async Task<User> FindParentUserAsync(IServiceProvider services, string userId)
    {
        if (string.IsNullOrEmpty(userId))
        {
            return null;
        }

        // The parent user is read straight from the parent store, so no user service of the parent runs with the
        // child tenant's request.
        var session = services.GetRequiredService<ISession>();

        return await session.Query<User, UserIndex>(index => index.UserId == userId).FirstOrDefaultAsync();
    }

    private async Task<string> GetParentTimeZoneAsync()
    {
        var siteService = _serviceProvider.GetService<ISiteService>();

        if (siteService is null)
        {
            return null;
        }

        return (await siteService.GetSiteSettingsAsync())?.TimeZoneId;
    }
}
