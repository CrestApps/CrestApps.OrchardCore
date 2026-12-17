using System.Security.Claims;
using CrestApps.OrchardCore.ContactCenter.Core.Models;
using CrestApps.OrchardCore.ContactCenter.Core.Services;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.ContactCenter.AI;

/// <summary>
/// The shared voicemail service the AI tools use: the same <see cref="SharedVoicemailService"/> as the Shared voicemail
/// page, with every queue's box and every action open. The tools check no permission; whoever may use the AI profile
/// may use them. The person using the AI, when signed in, is the one who claims, resolves or calls back.
/// </summary>
internal static class SharedVoicemailToolService
{
    /// <summary>
    /// Gets the service for one tool invocation: the site's <see cref="SharedVoicemailService"/> is replaced by one that
    /// grants full access; any other registered implementation is used as it is.
    /// </summary>
    /// <param name="services">The services of the tool invocation.</param>
    /// <returns>The shared voicemail service.</returns>
    public static ISharedVoicemailService Create(IServiceProvider services)
    {
        var registered = services.GetRequiredService<ISharedVoicemailService>();

        return registered is SharedVoicemailService
            ? ActivatorUtilities.CreateInstance<SharedVoicemailService>(services, new FullAccess())
            : registered;
    }

    /// <summary>
    /// Gets the access the tools act with: every queue's box and every action, as for someone who manages shared voicemail.
    /// </summary>
    /// <param name="user">The person using the AI, or <see langword="null"/>.</param>
    /// <returns>The access.</returns>
    public static SharedVoicemailAccess GetAccess(ClaimsPrincipal user)
        => new()
        {
            UserId = ContactCenterOperationsSupport.GetUserId(user),
            UserName = user?.Identity?.Name,
            CanAccess = true,
            AllQueues = true,
            CanManage = true,
        };

    private sealed class FullAccess : ISharedVoicemailAuthorizationService
    {
        public Task<SharedVoicemailAccess> GetAccessAsync(ClaimsPrincipal principal, CancellationToken cancellationToken = default)
            => Task.FromResult(GetAccess(principal));
    }
}
