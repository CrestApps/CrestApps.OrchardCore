using System.Text.Json;
using CrestApps.OrchardCore.Checkout;
using CrestApps.OrchardCore.Checkout.Core.Services;
using CrestApps.OrchardCore.Checkout.Handlers;
using CrestApps.OrchardCore.Core.Services;
using CrestApps.OrchardCore.Subscriptions.Core.Models;
using CrestApps.OrchardCore.Subscriptions.Core.Services;
using CrestApps.OrchardCore.Users;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Options;
using OrchardCore.Json;
using OrchardCore.Settings;
using OrchardCore.Users;

namespace CrestApps.OrchardCore.Subscriptions.Core.Handlers;

/// <summary>
/// Lets somebody who is not signed in buy a subscription, by creating and signing in their account as part
/// of the checkout.
/// </summary>
/// <remarks>
/// The account is created in <see cref="CompletingAsync"/>, before the checkout is marked complete, and deleted again
/// in <see cref="FailedAsync"/> when the checkout does not complete. Creating it after payment would leave a
/// paying customer with no account whenever account creation failed; creating it and leaving it behind on a
/// failure would let a visitor accumulate accounts by abandoning checkouts. The user store writes the account into
/// the completion's unit of work without committing it, so a completion that fails after the account was created
/// discards it with the rest, and the retry, which finds the checkout without an owner, creates it once. Only the id
/// of the account this checkout created is kept between those steps; the password never leaves the protected payment
/// session cache.
/// </remarks>
public sealed class UserRegistrationCheckoutHandler : CheckoutHandlerBase
{
    /// <summary>
    /// The cache purpose under which the registration password is held for the life of the checkout.
    /// </summary>
    public const string PasswordPurpose = "SubscriptionUserRegistrationPassword";

    private readonly UserManager<IUser> _userManager;
    private readonly SignInManager<IUser> _signInManager;
    private readonly GuestSessionTokenManager _guestTokenManager;
    private readonly PaymentSessionCache _paymentSessionCache;
    private readonly IDataProtectionProvider _dataProtectionProvider;
    private readonly ISiteService _siteService;
    private readonly IRoleGrantPolicy _roleGrantPolicy;
    private readonly DocumentJsonSerializerOptions _documentJsonSerializerOptions;

    // The accounts this scope created, by checkout session, so only the account a checkout created is signed in or
    // deleted again.
    private readonly Dictionary<string, string> _createdUserIds = new(StringComparer.Ordinal);

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="UserRegistrationCheckoutHandler"/> class.
    /// </summary>
    /// <param name="userManager">The user manager.</param>
    /// <param name="signInManager">The sign-in manager.</param>
    /// <param name="guestTokenManager">Tells whether the current request comes from the browser that holds the checkout.</param>
    /// <param name="paymentSessionCache">The cache that holds the password outside the database.</param>
    /// <param name="dataProtectionProvider">The data protection provider used to protect the password.</param>
    /// <param name="siteService">The site service used to read the subscription role settings.</param>
    /// <param name="roleGrantPolicy">The policy that says which roles a purchase may give.</param>
    /// <param name="documentJsonSerializerOptions">The document serializer options.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public UserRegistrationCheckoutHandler(
        UserManager<IUser> userManager,
        SignInManager<IUser> signInManager,
        GuestSessionTokenManager guestTokenManager,
        PaymentSessionCache paymentSessionCache,
        IDataProtectionProvider dataProtectionProvider,
        ISiteService siteService,
        IRoleGrantPolicy roleGrantPolicy,
        IOptions<DocumentJsonSerializerOptions> documentJsonSerializerOptions,
        IStringLocalizer<UserRegistrationCheckoutHandler> stringLocalizer)
    {
        _userManager = userManager;
        _signInManager = signInManager;
        _guestTokenManager = guestTokenManager;
        _paymentSessionCache = paymentSessionCache;
        _dataProtectionProvider = dataProtectionProvider;
        _siteService = siteService;
        _roleGrantPolicy = roleGrantPolicy;
        _documentJsonSerializerOptions = documentJsonSerializerOptions.Value;
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public override Task ActivatingAsync(CheckoutFlowActivatingContext context)
    {
        if (!SubscriptionCheckout.IsSubscriptionReference(context.Session.ReferenceType))
        {
            return Task.CompletedTask;
        }

        context.Session.Steps.Add(new CheckoutFlowStep
        {
            Key = SubscriptionConstants.StepKey.UserRegistration,
            Title = S["Registration"],
            Description = S["Manage your subscription by creating an account."],
            Order = 2,
            CollectData = true,
            Conceal = HasOwner(context.Session),
        });

        return Task.CompletedTask;
    }

    /// <inheritdoc/>
    public override Task InitializingAsync(CheckoutFlowInitializingContext context)
    {
        // Whether the step applies is a fact about the checkout, not about the request that loaded it. A
        // provider webhook and the reconciliation sweep both complete checkouts with no signed-in user at
        // all; deciding from the request would make them see a registration step the signed-in buyer never
        // had, and refuse to complete a purchase that was already paid for.
        foreach (var step in context.Flow.Session.Steps)
        {
            if (string.Equals(step.Key, SubscriptionConstants.StepKey.UserRegistration, StringComparison.Ordinal))
            {
                step.Conceal = HasOwner(context.Flow.Session);
            }
        }

        return Task.CompletedTask;
    }

    /// <inheritdoc/>
    public override async Task CompletingAsync(CheckoutFlowCompletingContext context)
    {
        var session = context.Flow.Session;

        // A checkout that already has an owner needs no account: the buyer was signed in when it began, or
        // an earlier attempt at completing it already created one.
        if (HasOwner(session))
        {
            return;
        }

        if (!session.SavedSteps.TryGetPropertyValue(SubscriptionConstants.StepKey.UserRegistration, out var node))
        {
            return;
        }

        var step = node.Deserialize<UserRegistrationStep>(_documentJsonSerializerOptions.SerializerOptions);

        if (step is null || step.IsGuest || step.User is null)
        {
            return;
        }

        var roleSettings = await _siteService.GetSettingsAsync<SubscriptionRoleSettings>();

        // Never the administrator role, under whatever name, nor a role that can manage users, roles or security,
        // whatever the settings were saved with: an account a purchase creates is a customer's.
        foreach (var roleName in roleSettings.RoleNames ?? [])
        {
            if (!string.IsNullOrWhiteSpace(roleName) &&
                await SubscriptionRoles.CanGrantAsync(_roleGrantPolicy, roleName))
            {
                step.User.RoleNames.Add(roleName);
            }
        }

        var password = await GetPasswordAsync(session.SessionId);

        var result = await _userManager.CreateAsync(step.User, password);

        if (!result.Succeeded)
        {
            throw new InvalidOperationException("Unable to create a user account for the subscriber.");
        }

        _createdUserIds[session.SessionId] = step.User.UserId;

        // The account that was just created owns this checkout, so everything the completion writes is
        // attributed to the subscriber rather than left ownerless.
        session.OwnerId = step.User.UserId;
    }

    /// <inheritdoc/>
    public override async Task CompletedAsync(CheckoutFlowCompletedContext context)
    {
        var session = context.Flow.Session;
        var sessionId = session.SessionId;

        if (!_createdUserIds.Remove(sessionId, out var userId))
        {
            return;
        }

        await _paymentSessionCache.RemoveAsync(sessionId, PasswordPurpose);

        // The new account is signed in only in the browser that was given this checkout, which proves it with the same token
        // that lets it open the checkout. Completed any other way, such as by the reconciliation sweep, the account is there
        // for the customer's next visit.
        if (session is not CheckoutSession { GuestTokenHash: var guestTokenHash } ||
            !_guestTokenManager.Verify(CheckoutSessionStore.GuestTokenScope, sessionId, guestTokenHash))
        {
            return;
        }

        var user = await _userManager.FindByIdAsync(userId);

        if (user is not null && await _signInManager.CanSignInAsync(user))
        {
            await _signInManager.SignInAsync(user, isPersistent: false);
        }
    }

    /// <inheritdoc/>
    public override async Task FailedAsync(CheckoutFlowFailedContext context)
    {
        // Only the account this checkout created is deleted: it is found by the id it was created with, never by
        // a name an existing account could share.
        var session = context.Flow.Session;

        if (!_createdUserIds.Remove(session.SessionId, out var userId))
        {
            return;
        }

        var user = await _userManager.FindByIdAsync(userId);

        if (user is not null)
        {
            await _userManager.DeleteAsync(user);
        }

        // The checkout goes back to having no owner. Naming the deleted account would hide the checkout from the
        // visitor who started it, and stop a retry from creating the account again.
        if (string.Equals(session.OwnerId, userId, StringComparison.Ordinal))
        {
            session.OwnerId = null;
        }
    }

    private async Task<string> GetPasswordAsync(string sessionId)
    {
        var protectedPassword = await _paymentSessionCache.GetAsync<string>(sessionId, PasswordPurpose);

        if (string.IsNullOrEmpty(protectedPassword))
        {
            throw new InvalidOperationException("The registration password is no longer available for this checkout.");
        }

        return _dataProtectionProvider
            .CreateProtector(SubscriptionConstants.ProtectorPurposes.UserRegistrationStep)
            .Unprotect(protectedPassword);
    }

    private static bool HasOwner(ICheckoutFlowSession session)
        => !string.IsNullOrEmpty(session?.OwnerId);
}
