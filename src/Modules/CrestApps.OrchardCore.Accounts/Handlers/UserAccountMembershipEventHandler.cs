using CrestApps.OrchardCore.Accounts.Models;
using CrestApps.OrchardCore.Accounts.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using OrchardCore.Users.Handlers;
using OrchardCore.Users.Models;

namespace CrestApps.OrchardCore.Accounts.Handlers;

/// <summary>
/// Makes the account change the Account Membership card of the user editor asked for, once the user is saved: a new
/// user gets their id only when created, and an edited user's form may still fail validation. Then it sets the user's
/// account admins' role (<see cref="AccountAdministratorRoles"/>).
/// </summary>
internal sealed class UserAccountMembershipEventHandler : UserEventHandlerBase
{
    private readonly IServiceProvider _serviceProvider;

    public UserAccountMembershipEventHandler(IServiceProvider serviceProvider)
    {
        _serviceProvider = serviceProvider;
    }

    public override Task CreatedAsync(UserCreateContext context)
        => ApplyAsync(context.User as User);

    public override Task UpdatedAsync(UserUpdateContext context)
        => ApplyAsync(context.User as User);

    private async Task ApplyAsync(User user)
    {
        if (user is null || string.IsNullOrEmpty(user.UserId))
        {
            return;
        }

        // Resolved here, not injected: the user manager constructs every user event handler, and the content manager
        // behind the service must not be built with it.
        await _serviceProvider.GetRequiredService<UserAccountMembershipService>()
            .ApplyPendingAsync(user, user.UserId, user.UserName, user.Email);

        // An account admin keeps the account admins' role even when the user editor took it away, and one made an admin
        // before the role was configured gets it the next time their user is saved.
        if (!string.IsNullOrWhiteSpace(_serviceProvider.GetService<IOptions<AccountMembersOptions>>()?.Value.AdministratorRoleName))
        {
            await _serviceProvider.GetRequiredService<AccountAdministratorRoles>().SyncAsync(user.UserId);
        }
    }
}
