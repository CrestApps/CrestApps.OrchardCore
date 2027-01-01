using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Filters;
using OrchardCore.Users;
using OrchardCore.Users.Events;
using OrchardCore.Users.ViewModels;

namespace CrestApps.OrchardCore.Users.Filters;

/// <summary>
/// Asks the login policies (<see cref="ILoginFormEvent.ValidatingLoginAsync"/>) before Orchard Core links an external login
/// to an existing account and signs in to it with the account's password. Orchard Core asks them when the external provider
/// sends the browser back, but not when the form that follows is posted, and a refusal there leaves the provider's cookie in
/// place. So a password held until the owner confirms the address
/// (<see cref="Services.EmailOwnershipLoginFormEvent.ValidatingLoginAsync"/>) still signed in when the form was posted
/// directly. As on the login page, they are asked once the password is right.
/// </summary>
/// <remarks>
/// It runs on that action alone (<see cref="LinkExternalLoginPolicyConvention"/>).
/// </remarks>
public sealed class LinkExternalLoginPolicyFilter : IAsyncActionFilter
{
    private readonly SignInManager<IUser> _signInManager;
    private readonly UserManager<IUser> _userManager;
    private readonly IEnumerable<ILoginFormEvent> _loginFormEvents;

    public LinkExternalLoginPolicyFilter(
        SignInManager<IUser> signInManager,
        UserManager<IUser> userManager,
        IEnumerable<ILoginFormEvent> loginFormEvents)
    {
        _signInManager = signInManager;
        _userManager = userManager;
        _loginFormEvents = loginFormEvents;
    }

    /// <inheritdoc/>
    public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(next);

        // The account is found as the action finds it: by the address the provider gave. Without one the action signs
        // nobody in.
        if (await _signInManager.GetExternalLoginInfoAsync() is { } login &&
            login.GetEmail() is { Length: > 0 } email &&
            await _userManager.FindByEmailAsync(email) is { } user &&
            await IsPasswordRightAsync(context, user))
        {
            foreach (var loginFormEvent in _loginFormEvents)
            {
                if (await loginFormEvent.ValidatingLoginAsync(user) is { } refusal)
                {
                    context.Result = refusal;

                    return;
                }
            }
        }

        await next();
    }

    // The action refuses a wrong password itself, and counts it toward the lockout. It checks the password it is given once
    // more, so it is given an empty one then, which no account has: the answer here decides. The password is read from the
    // action's own form, and without that form the policies are asked.
    private async Task<bool> IsPasswordRightAsync(ActionExecutingContext context, IUser user)
    {
        if (context.ActionArguments.Values.OfType<LinkExternalLoginViewModel>().FirstOrDefault() is not { } form)
        {
            return true;
        }

        if (!string.IsNullOrEmpty(form.Password) &&
            (await _signInManager.CheckPasswordSignInAsync(user, form.Password, lockoutOnFailure: false)).Succeeded)
        {
            return true;
        }

        form.Password = string.Empty;

        return false;
    }
}
