using CrestApps.OrchardCore.Accounts.Services;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Users.Handlers;
using OrchardCore.Users.Models;

namespace CrestApps.OrchardCore.Accounts.Handlers;

/// <summary>
/// Makes the account change the Account Membership card of the user editor asked for, once the user is saved: a new
/// user gets their id only when created, and an edited user's form may still fail validation.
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

    private Task ApplyAsync(User user)
    {
        if (user is null || string.IsNullOrEmpty(user.UserId))
        {
            return Task.CompletedTask;
        }

        // Resolved here, not injected: the user manager constructs every user event handler, and the content manager
        // behind the service must not be built with it.
        return _serviceProvider.GetRequiredService<UserAccountMembershipService>()
            .ApplyPendingAsync(user, user.UserId, user.UserName, user.Email);
    }
}
