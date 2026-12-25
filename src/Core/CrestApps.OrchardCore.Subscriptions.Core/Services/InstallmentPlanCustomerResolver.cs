using System.ComponentModel.DataAnnotations;
using CrestApps.OrchardCore.Subscriptions.Services;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Localization;
using OrchardCore.Users;
using OrchardCore.Users.Models;
using OrchardCore.Users.Services;

namespace CrestApps.OrchardCore.Subscriptions.Core.Services;

/// <summary>
/// Finds the customer an installment plan is made for, or creates an account for a new one, as
/// <see cref="CreateInstallmentPlanRequest"/> asks.
/// </summary>
public sealed class InstallmentPlanCustomerResolver
{
    private readonly UserManager<IUser> _userManager;
    private readonly IUserService _userService;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="InstallmentPlanCustomerResolver"/> class.
    /// </summary>
    /// <param name="userManager">The user manager, which creates the new customer's account.</param>
    /// <param name="userService">The user service, which finds an existing customer.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public InstallmentPlanCustomerResolver(
        UserManager<IUser> userManager,
        IUserService userService,
        IStringLocalizer<InstallmentPlanCustomerResolver> stringLocalizer)
    {
        _userManager = userManager;
        _userService = userService;
        S = stringLocalizer;
    }

    /// <summary>
    /// Returns the request's customer, creating the new customer's account when the request names one, or why it can't.
    /// </summary>
    /// <param name="request">The plan request.</param>
    /// <returns>The customer and their user id, or the field and message of the error.</returns>
    public async Task<(IUser User, string UserId, KeyValuePair<string, string> Error)> ResolveAsync(CreateInstallmentPlanRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);

        var (user, error) = await FindOrCreateAsync(request);

        return user is null
            ? (null, null, error)
            : (user, await _userManager.GetUserIdAsync(user), default);
    }

    private async Task<(IUser User, KeyValuePair<string, string> Error)> FindOrCreateAsync(CreateInstallmentPlanRequest request)
    {
        if (!string.IsNullOrEmpty(request.CustomerUserId))
        {
            var existing = await _userService.GetUserByUniqueIdAsync(request.CustomerUserId);

            return existing is null
                ? (null, new KeyValuePair<string, string>(nameof(request.CustomerUserId), S["The selected customer could not be found."]))
                : (existing, default);
        }

        var name = request.NewCustomerName?.Trim();
        var email = request.NewCustomerEmail?.Trim();

        if (string.IsNullOrEmpty(name) || string.IsNullOrEmpty(email))
        {
            return (null, new KeyValuePair<string, string>(nameof(request.CustomerUserId), S["Choose a customer, or enter a new customer's name and email."]));
        }

        if (!new EmailAddressAttribute().IsValid(email))
        {
            return (null, new KeyValuePair<string, string>(nameof(request.NewCustomerEmail), S["Enter a valid email address."]));
        }

        if (await _userManager.FindByEmailAsync(email) is not null)
        {
            return (null, new KeyValuePair<string, string>(nameof(request.NewCustomerEmail), S["A customer with this email already exists. Choose them from the list instead."]));
        }

        // The account has no password. The customer sets one with "Forgot password" when they want to sign in to
        // see or pay their payments; until then nothing can sign in to it.
        var user = new User
        {
            UserName = await CreateUserNameAsync(email),
            Email = email,
            EmailConfirmed = false,
            IsEnabled = true,
        };

        var created = await _userManager.CreateAsync(user);

        if (!created.Succeeded)
        {
            var message = string.Join(" ", created.Errors.Select(error => error.Description));

            return (null, new KeyValuePair<string, string>(nameof(request.NewCustomerEmail), S["The customer could not be created: {0}", message]));
        }

        return (user, default);
    }

    // A user name is derived from the email, because sites restrict which characters a user name may contain (often
    // to letters and digits) and an email rarely fits. A taken name gets a number until it is free.
    private async Task<string> CreateUserNameAsync(string email)
    {
        var allowed = _userManager.Options?.User?.AllowedUserNameCharacters;
        var localPart = email.Split('@')[0];

        var baseName = string.IsNullOrEmpty(allowed)
            ? localPart
            : new string(localPart.Where(allowed.Contains).ToArray());

        if (string.IsNullOrEmpty(baseName))
        {
            baseName = "customer";
        }

        var candidate = baseName;

        for (var suffix = 2; await _userManager.FindByNameAsync(candidate) is not null; suffix++)
        {
            candidate = baseName + suffix.ToString(System.Globalization.CultureInfo.InvariantCulture);
        }

        return candidate;
    }
}
