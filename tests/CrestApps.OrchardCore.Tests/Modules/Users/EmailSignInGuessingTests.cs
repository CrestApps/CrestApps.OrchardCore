using System.Security.Claims;
using CrestApps.OrchardCore.Users;
using CrestApps.OrchardCore.Users.Controllers;
using CrestApps.OrchardCore.Users.Core.Services;
using CrestApps.OrchardCore.Users.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Localization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using OrchardCore.DisplayManagement.Notify;
using OrchardCore.Entities;
using OrchardCore.Settings;
using OrchardCore.Users;
using OrchardCore.Users.Events;
using OrchardCore.Users.Models;
using OrchardCore.Users.Services;

namespace CrestApps.OrchardCore.Tests.Modules.Users;

/// <summary>
/// Review 11 (C9, C10 and the timing note): e-mail code sign-in over the real code store, attempt limiter, user manager
/// and Orchard Core's user store on SQLite. A code has eight digits; a network's wrong codes for an account stop its new
/// codes for a day, never the owner's elsewhere; an account gets at most ten codes a day from one network and fifty in
/// all, and every form of its address shares one send count; the pages do the same work for an address without an
/// account; and signing in by code to an account whose credentials nobody proved ends every other session and token at
/// once, and holds those credentials until the owner confirms.
/// </summary>
public sealed class EmailSignInGuessingTests : IAsyncLifetime
{
    private const string Email = "kate@example.test";

    private EmailSignInHarness _harness;

    // Identity's lockout only paces guessing, and a site may turn it off: these show the code's own limits.
    public async ValueTask InitializeAsync()
        => _harness = await EmailSignInHarness.CreateAsync(services =>
        {
            services.Configure<IdentityOptions>(options => options.Lockout.MaxFailedAccessAttempts = 1000);

            // The second factors of Orchard Core's Passkeys and Authenticator app features.
            services.AddTransient<PasskeyTwoFactorTokenProvider>().AddTransient<AuthenticatorTokenProvider<IUser>>().AddTransient<EmailTokenProvider<IUser>>();
            services.Configure<IdentityOptions>(options =>
            {
                options.Tokens.ProviderMap[UserConstants.PasskeyTwoFactorProvider] = new TokenProviderDescriptor(typeof(PasskeyTwoFactorTokenProvider));
                options.Tokens.ProviderMap[TokenOptions.DefaultAuthenticatorProvider] = new TokenProviderDescriptor(typeof(AuthenticatorTokenProvider<IUser>));
                options.Tokens.ProviderMap[TokenOptions.DefaultEmailProvider] = new TokenProviderDescriptor(typeof(EmailTokenProvider<IUser>));
            });
            services.Configure<TwoFactorOptions>(options =>
            {
                options.Providers.Add(UserConstants.PasskeyTwoFactorProvider);
                options.Providers.Add(TokenOptions.DefaultAuthenticatorProvider);
            });
        });

    public async ValueTask DisposeAsync()
        => await _harness.DisposeAsync();

    [Fact]
    public async Task ACode_HasEightDigits()
    {
        // Arrange
        await CreateUserAsync();

        // Act
        var code = await RequestCodeAsync();

        // Assert
        Assert.Matches("^[0-9]{8}$", code);
    }

    [Fact]
    public async Task TenWrongCodesFromOneNetwork_StopNewCodesForThatNetworkForADay_NotTheOwnersElsewhere()
    {
        // Arrange: two codes, each guessed wrong as often as a code allows, from one network.
        await CreateUserAsync();
        _harness.RemoteAddress = "198.51.100.9";

        for (var round = 0; round < 2; round++)
        {
            var wrong = Wrong(await RequestCodeAsync());

            for (var i = 0; i < EmailSignInCodes.MaxAttempts; i++)
            {
                await PostCodeAsync(wrong);
            }

            _harness.Now = _harness.Now.AddMinutes(16);
        }

        var sent = _harness.Sender.Sent.Count;

        // Act: round 2, #4 - the guesser's network gets no new code, but the owner on another network signs in.
        await AskForCodeAsync(Email);
        var sentToTheGuesser = _harness.Sender.Sent.Count - sent;

        _harness.RemoteAddress = "203.0.113.7";
        var owner = await PostCodeAsync(await RequestCodeAsync());

        // Assert
        Assert.Equal(0, sentToTheGuesser);
        Assert.IsType<LocalRedirectResult>(owner);
        Assert.Single(_harness.SignIns);
    }

    [Fact]
    public async Task AnAccount_IsSentAtMostFiftyCodesADay_FromEveryNetworkTogether()
    {
        // Arrange
        await CreateUserAsync();

        // Act: ten networks, each asking within its own limits.
        for (var network = 0; network < 10; network++)
        {
            _harness.RemoteAddress = "198.51.100." + (network + 1);

            for (var i = 0; i < 6; i++)
            {
                await AskForCodeAsync(Email);
                _harness.Now = _harness.Now.AddMinutes(16);
            }
        }

        // Assert
        Assert.Equal(50, _harness.Sender.Sent.Count);
    }

    [Fact]
    public async Task AnAccount_IsSentAtMostTenCodesADay_FromOneNetwork()
    {
        // Arrange
        await CreateUserAsync();

        // Act: one ask every 16 minutes, inside the per-address limit of three each 15 minutes.
        for (var i = 0; i < 11; i++)
        {
            await AskForCodeAsync(Email);
            _harness.Now = _harness.Now.AddMinutes(16);
        }

        // Assert
        Assert.Equal(10, _harness.Sender.Sent.Count);
    }

    [Fact]
    public async Task EveryFormOfAnAddress_SharesItsSendCount()
    {
        // Arrange: three codes for the address, the most it gets in 15 minutes.
        await CreateUserAsync();

        for (var i = 0; i < 3; i++)
        {
            await AskForCodeAsync(Email);
        }

        // Act: the Kelvin sign finds the same account, as Orchard Core's lookup normalizes the address.
        await AskForCodeAsync("Kate@example.test");

        // Assert
        Assert.Equal(3, _harness.Sender.Sent.Count);
    }

    [Fact]
    public async Task TheRequestPage_DoesTheSameWork_ForAnAddressWithNoAccount()
    {
        // Arrange
        await CreateUserAsync();

        // Act
        _harness.RecordingCache.Clear();
        await AskForCodeAsync(Email);
        var forAnAccount = _harness.RecordingCache.Operations;

        _harness.RecordingCache.Clear();
        await AskForCodeAsync("nobody@example.test");
        var forNoAccount = _harness.RecordingCache.Operations;

        // Assert
        Assert.Single(_harness.Sender.Sent);
        Assert.Equal(forAnAccount, forNoAccount);
    }

    [Fact]
    public async Task TheCodePage_DoesTheSameWork_ForAnAddressWithNoAccount()
    {
        // Arrange: a code was asked for both addresses.
        await CreateUserAsync();
        var wrong = Wrong(await RequestCodeAsync());
        await AskForCodeAsync("nobody@example.test");

        // Act
        _harness.RecordingCache.Clear();
        await PostCodeAsync(wrong);
        var forAnAccount = _harness.RecordingCache.Operations;

        _harness.RecordingCache.Clear();
        await PostCodeAsync(wrong, "nobody@example.test");
        var forNoAccount = _harness.RecordingCache.Operations;

        // Assert
        Assert.Equal(forAnAccount, forNoAccount);
    }

    [Fact]
    public async Task ACodeSignIn_ToAnAccountWithCredentialsInDoubt_EndsEveryOtherSessionAndToken()
    {
        // Arrange: whoever registered with the address set a password and linked GitHub; it was never proved. Their
        // browser signed in five minutes ago.
        var stampBefore = await CreateUserAsync();
        var squatterSignedIn = _harness.Now.AddMinutes(-5);

        // Act: the owner signs in with a code.
        var result = await PostCodeAsync(await RequestCodeAsync());

        // Assert: signed in with nothing removed or proved, as before (MD1, K3)...
        Assert.IsType<LocalRedirectResult>(result);

        var account = await FindAsync();
        Assert.True(await CheckPasswordAsync(account));
        Assert.Single(account.LoginInfos);
        Assert.False(UserEmailOwnership.IsVerified(account.Properties, account.Email));

        var signIn = Assert.Single(_harness.SignIns);
        Assert.Contains(signIn.Claims, claim => claim.Type == UserCredentialsProof.AuthenticationMethodReferenceClaim && claim.Value == UserCredentialsProof.EmailedCodeMethod);
        Assert.Contains(signIn.Claims, claim => claim.Type == UserCredentialsProof.CodeSessionCredentialsClaim && claim.Value == UserCredentialsProof.CredentialsFingerprint(account));

        // ...but every other sign-in ends now: a new stamp, a cookie issued before refused at once, OpenID tokens revoked.
        Assert.NotEqual(stampBefore, account.SecurityStamp);
        Assert.True(UserCredentialsProof.AreUnprovedCredentialsHeld(account));
        Assert.True(await _harness.CredentialsResets.IsBeforeResetAsync("user-1", squatterSignedIn, stampBefore, TestContext.Current.CancellationToken));
        Assert.False(await _harness.CredentialsResets.IsBeforeResetAsync("user-1", _harness.Now, account.SecurityStamp, TestContext.Current.CancellationToken));
        Assert.Equal(["user-1"], _harness.Revoked);
    }

    [Fact]
    public async Task AfterTheOwnersCodeSignIn_TheUnprovedPassword_SignsNobodyIn_UntilTheOwnerConfirms()
    {
        // Round 2, #4: whoever registered with the owner's address signed straight back in with their password after
        // the owner's code sign-in, and could then keep the owner from ever confirming.
        await CreateUserAsync();
        await PostCodeAsync(await RequestCodeAsync());

        var account = await FindAsync();

        // Act
        var passwordWhileHeld = await ValidateLoginAsync(account, new DefaultHttpContext());

        var codeContext = new DefaultHttpContext();
        EmailOwnershipLoginFormEvent.MarkEmailedCodeSignIn(codeContext);
        var codeWhileHeld = await ValidateLoginAsync(account, codeContext);

        UserCredentialsProof.ReleaseUnprovedCredentials(account);
        var passwordOnceReleased = await ValidateLoginAsync(account, new DefaultHttpContext());

        // Assert
        Assert.IsType<RedirectToRouteResult>(passwordWhileHeld);
        Assert.Null(codeWhileHeld);
        Assert.Null(passwordOnceReleased);
    }

    [Fact]
    public async Task ARefusedCodeSignIn_ToAnAccountWithCredentialsInDoubt_EndsNothing()
    {
        // Arrange
        var stampBefore = await CreateUserAsync();
        var code = await RequestCodeAsync();

        // Act
        var result = await _harness.InRequestAsync(services => _harness.CreateController(services, [new RefusingLoginFormEvent()]).Code(new EmailSignInViewModel { Email = Email, Code = code }));

        // Assert
        Assert.IsType<ForbidResult>(result);
        Assert.Equal(stampBefore, (await FindAsync()).SecurityStamp);
        Assert.Empty(_harness.Revoked);
        Assert.Empty(_harness.SignIns);
    }

    /// <summary>
    /// Turning on two-factor sign-in ended the hold, on the idea that a second factor was still asked for. Orchard Core asks
    /// for none after an external login, so whoever registered with the owner's address got back in with the login they had
    /// linked. The hold stays, and the owner gets back in from the mailbox, with the second factor kept.
    /// </summary>
    [Fact]
    public async Task AHeldAccount_ThatTurnedOnTwoFactorSignIn_IsStillRefused_UntilThePasswordIsResetFromTheMailbox()
    {
        // Arrange: the owner signed in with a code, so the unproved password and login are held, then turned it on.
        await CreateUserAsync();
        await PostCodeAsync(await RequestCodeAsync());
        await _harness.InRequestAsync(async services =>
        {
            var manager = services.GetRequiredService<UserManager<IUser>>();

            return await manager.SetTwoFactorEnabledAsync(await manager.FindByIdAsync("user-1"), true);
        });

        var held = await FindAsync();
        Assert.True(held.TwoFactorEnabled);

        // Act
        var whileHeld = await ValidateLoginAsync(held, new DefaultHttpContext());
        await ResetPasswordAsync(fromEmailedLink: true);
        var reset = await FindAsync();
        var onceReset = await ValidateLoginAsync(reset, new DefaultHttpContext());

        // Assert
        Assert.Equal("Login", Assert.IsType<RedirectToRouteResult>(whileHeld).RouteName);
        Assert.Null(onceReset);
        Assert.False(UserCredentialsProof.AreUnprovedCredentialsHeld(reset));
        Assert.True(reset.TwoFactorEnabled);
        Assert.Empty(reset.LoginInfos);
    }

    /// <summary>
    /// Orchard Core shows the authenticator key it made when the setup page was first opened, and keeps earlier recovery
    /// codes, so whoever opened that page before the owner knew the second factor the owner then turned on.
    /// </summary>
    [Fact]
    public async Task ACodeSignIn_ThatHoldsTheCredentials_ForgetsTheAuthenticatorKeyAndRecoveryCodesFromBefore()
    {
        // Arrange
        await CreateUserAsync();
        await _harness.InRequestAsync(async services =>
        {
            var manager = services.GetRequiredService<UserManager<IUser>>();
            var user = await manager.FindByIdAsync("user-1");

            Assert.True((await manager.ResetAuthenticatorKeyAsync(user)).Succeeded);
            Assert.Equal(3, (await manager.GenerateNewTwoFactorRecoveryCodesAsync(user, 3)).Count());

            return true;
        });
        Assert.Equal((true, 3), await SecondFactorsAsync());

        // Act
        await PostCodeAsync(await RequestCodeAsync());

        // Assert
        Assert.True(UserCredentialsProof.AreUnprovedCredentialsHeld(await FindAsync()));
        Assert.Equal((false, 0), await SecondFactorsAsync());
    }

    private Task<(bool HasKey, int RecoveryCodes)> SecondFactorsAsync()
        => _harness.InRequestAsync(async services =>
        {
            var manager = services.GetRequiredService<UserManager<IUser>>();
            var user = await manager.FindByIdAsync("user-1");

            return (await manager.GetAuthenticatorKeyAsync(user) is not null, await manager.CountRecoveryCodesAsync(user));
        });

    /// <summary>
    /// Review 4, Medium 4: round 3 lifted the hold whenever a code could no longer sign in to the account. Whoever
    /// registered with the owner's address then signed in with their password once an administrator gave the account an
    /// admin-panel role, and with their linked external login once the site turned local sign-in off. Those still refuse,
    /// sending the user to reset the password from the mailbox.
    /// </summary>
    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public async Task AHeldAccount_ThatGainedAProtectedRoleOrLostLocalSignIn_IsStillRefused(bool protectedRole, bool localLoginOff)
    {
        // Arrange: the owner signed in with a code, so the unproved password and login are held.
        await CreateUserAsync();
        await PostCodeAsync(await RequestCodeAsync());

        var account = await FindAsync();
        Assert.True(UserCredentialsProof.AreUnprovedCredentialsHeld(account));

        if (protectedRole)
        {
            account.RoleNames.Add("Editors");
        }

        var roleGrantPolicy = new Mock<IRoleGrantPolicy>();
        roleGrantPolicy.Setup(policy => policy.IsSecurityCriticalAsync("Editors", It.IsAny<CancellationToken>())).ReturnsAsync(true);

        // Act
        var result = await ValidateLoginAsync(account, new DefaultHttpContext(), localLoginOff, roleGrantPolicy.Object);

        // Assert
        var redirect = Assert.IsType<RedirectToRouteResult>(result);
        Assert.Equal("Login", redirect.RouteName);
    }

    /// <summary>
    /// The hold belongs to the "Confirm email ownership" feature, which stays on for the Customers feature when signing in
    /// with a code is turned off. The refusal then sent the user to the code page's route, which no longer exists, so every
    /// sign-in of a held account ended in an error page.
    /// </summary>
    [Fact]
    public async Task AHeldAccount_OnceCodeSignInIsTurnedOff_IsSentToTheLoginPage()
    {
        // Arrange
        await CreateUserAsync();
        await PostCodeAsync(await RequestCodeAsync());

        var account = await FindAsync();

        // Act
        var result = await ValidateLoginAsync(account, new DefaultHttpContext(), hasCodePages: false);

        // Assert
        Assert.Equal("Login", Assert.IsType<RedirectToRouteResult>(result).RouteName);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task StaffWhoMayEditTheUser_EndTheHold_WithoutProvingTheAddress(bool mayEditUser)
    {
        // Arrange
        await CreateUserAsync();
        await PostCodeAsync(await RequestCodeAsync());

        // Act
        var result = await ReleaseAsync("staff-1", mayEditUser);

        // Assert
        var account = await FindAsync();
        Assert.Equal(!mayEditUser, UserCredentialsProof.AreUnprovedCredentialsHeld(account));
        Assert.False(UserEmailOwnership.IsVerified(account.Properties, account.Email));
        Assert.IsType(mayEditUser ? typeof(RedirectToActionResult) : typeof(ForbidResult), result);
        Assert.Equal(mayEditUser, await ValidateLoginAsync(account, new DefaultHttpContext()) is null);
    }

    [Fact]
    public async Task ACodeSession_CannotEndTheHoldOnItsOwnAccount()
    {
        // Arrange
        await CreateUserAsync();
        await PostCodeAsync(await RequestCodeAsync());

        // Act
        var result = await ReleaseAsync("user-1", mayEditUser: true);

        // Assert
        Assert.IsType<ForbidResult>(result);
        Assert.True(UserCredentialsProof.AreUnprovedCredentialsHeld(await FindAsync()));
    }

    private Task<IActionResult> ReleaseAsync(string staffUserId, bool mayEditUser)
        => _harness.InRequestAsync(services =>
        {
            var authorization = new Mock<IAuthorizationService>();
            authorization
                .Setup(service => service.AuthorizeAsync(It.IsAny<ClaimsPrincipal>(), It.IsAny<object>(), It.IsAny<IEnumerable<IAuthorizationRequirement>>()))
                .ReturnsAsync(mayEditUser ? AuthorizationResult.Success() : AuthorizationResult.Failed());

            var controller = new HeldCredentialsController(
                services.GetRequiredService<UserManager<IUser>>(),
                authorization.Object,
                Mock.Of<INotifier>(),
                Mock.Of<IHtmlLocalizer<HeldCredentialsController>>(localizer => localizer[It.IsAny<string>()] == new LocalizedHtmlString("x", "x")),
                NullLogger<HeldCredentialsController>.Instance)
            {
                ControllerContext = new ControllerContext
                {
                    HttpContext = new DefaultHttpContext
                    {
                        User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, staffUserId)], "Test")),
                    },
                },
            };

            return controller.Release("user-1");
        });

    [Fact]
    public async Task APasswordResetFromTheMailbox_EndsTheHold_AndRemovesTheUnprovedLogin()
    {
        // Arrange: the owner signed in with a code, so the unproved password and GitHub login are held.
        await CreateUserAsync();
        await PostCodeAsync(await RequestCodeAsync());
        Assert.True(UserCredentialsProof.AreUnprovedCredentialsHeld(await FindAsync()));

        // Act: Orchard Core's reset page, opened from the link it e-mailed to the address, raised ResettingPasswordAsync,
        // reset the password and raised PasswordResetAsync.
        await ResetPasswordAsync(fromEmailedLink: true);

        // Assert: the address is proved, the hold is over, the password stays and the login nobody proved is gone.
        var reset = await FindAsync();
        Assert.False(UserCredentialsProof.AreUnprovedCredentialsHeld(reset));
        Assert.True(UserEmailOwnership.IsVerified(reset.Properties, reset.Email));
        Assert.True(await CheckPasswordAsync(reset));
        Assert.Empty(reset.LoginInfos);
        Assert.Null(await ValidateLoginAsync(reset, new DefaultHttpContext()));
    }

    // An account that uses two-factor sign-in keeps a second factor: a reset doesn't take the only one it has, and then the
    // hold stays for an administrator to end. With another method, or without two-factor sign-in, the reset ends the hold.
    [Theory]
    [InlineData(true, false, true)]
    [InlineData(true, true, false)]
    [InlineData(false, false, false)]
    public async Task APasswordReset_KeepsTheOnlySecondFactor_AndTheHold(bool twoFactor, bool authenticatorApp, bool kept)
    {
        // Arrange: the owner signed in with a code, added a passkey and turned two-factor sign-in on.
        await CreateUserAsync();
        await PostCodeAsync(await RequestCodeAsync());
        await _harness.AddPasskeyAsync("user-1");
        await _harness.InRequestAsync(async services =>
        {
            var manager = services.GetRequiredService<UserManager<IUser>>();
            var user = await manager.FindByIdAsync("user-1");

            if (authenticatorApp)
            {
                Assert.True((await manager.ResetAuthenticatorKeyAsync(user)).Succeeded);
            }

            return await manager.SetTwoFactorEnabledAsync(user, twoFactor);
        });

        // Act
        await ResetPasswordAsync(fromEmailedLink: true);

        // Assert
        var reset = await FindAsync();
        Assert.Equal(kept, UserCredentialsProof.AreUnprovedCredentialsHeld(reset));
        Assert.Equal(kept, UserCredentialsProof.HasPasskeys(reset));
        Assert.Equal(!kept, UserEmailOwnership.IsVerified(reset.Properties, reset.Email));
        Assert.Equal(twoFactor, reset.TwoFactorEnabled);
    }

    // The reset confirms the address, so on a site that offers email as a method the account has one once it is done.
    [Fact]
    public async Task APasswordReset_CountsTheEmailMethod_AsTheResetLeavesIt()
    {
        // Arrange
        _harness.Services.GetRequiredService<IOptions<TwoFactorOptions>>().Value.Providers.Add(TokenOptions.DefaultEmailProvider);
        await _harness.CreateUserAsync(new User { UserId = "user-1", UserName = "kate", Email = Email, EmailConfirmed = false, IsEnabled = true });
        await PostCodeAsync(await RequestCodeAsync());
        await _harness.AddPasskeyAsync("user-1");
        await _harness.InRequestAsync(async services =>
        {
            var manager = services.GetRequiredService<UserManager<IUser>>();

            return await manager.SetTwoFactorEnabledAsync(await manager.FindByIdAsync("user-1"), true);
        });
        Assert.False((await FindAsync()).EmailConfirmed);

        // Act
        await ResetPasswordAsync(fromEmailedLink: true);

        // Assert
        var reset = await FindAsync();
        Assert.False(UserCredentialsProof.AreUnprovedCredentialsHeld(reset));
        Assert.True(reset.EmailConfirmed);
        Assert.True(reset.TwoFactorEnabled);
    }

    [Fact]
    public async Task APasswordResetByAnAdministrator_KeepsTheHold_AndProvesNothing()
    {
        // Arrange: the owner signed in with a code, so the unproved password and GitHub login are held.
        await CreateUserAsync();
        await PostCodeAsync(await RequestCodeAsync());
        Assert.True(UserCredentialsProof.AreUnprovedCredentialsHeld(await FindAsync()));

        // Act: the admin's Edit Password page reset it, which raises PasswordResetAsync but never ResettingPasswordAsync.
        await ResetPasswordAsync(fromEmailedLink: false);

        // Assert: the hold stays and the address is not proved; the unproved login is kept for the owner's own proof.
        var reset = await FindAsync();
        Assert.True(UserCredentialsProof.AreUnprovedCredentialsHeld(reset));
        Assert.False(UserEmailOwnership.IsVerified(reset.Properties, reset.Email));
        Assert.NotEmpty(reset.LoginInfos);
    }

    // #1800: the page after the reset said only that the password was reset, so the owner found out that a login or a passkey
    // was gone when it no longer worked.
    [Theory]
    [InlineData(true, 0, "external logins (GitHub)")]
    [InlineData(false, 1, "Resetting the password removed this account's passkeys")]
    [InlineData(true, 2, "external logins (GitHub)", "This account's passkeys were removed too.")]
    [InlineData(false, 0)]
    public async Task APasswordResetFromTheMailbox_SaysWhatItRemoved(bool withLogin, int passkeys, params string[] expected)
    {
        // Arrange
        await _harness.CreateUserAsync(new User { UserId = "user-1", UserName = "kate", Email = Email, EmailConfirmed = true, IsEnabled = true }, withLogin: withLogin);

        for (var passkey = 1; passkey <= passkeys; passkey++)
        {
            await _harness.AddPasskeyAsync("user-1", (byte)passkey);
        }

        await PostCodeAsync(await RequestCodeAsync());
        Assert.True(UserCredentialsProof.AreUnprovedCredentialsHeld(await FindAsync()));
        var notifier = new RecordingNotifier();

        // Act
        await ResetPasswordAsync(fromEmailedLink: true, notifier);

        // Assert
        Assert.Equal(expected.Length, notifier.Messages.Count);
        Assert.All(expected, (text, index) => Assert.Contains(text, notifier.Messages[index], StringComparison.Ordinal));
    }

    [Fact]
    public async Task APasswordResetThatRemovesNothing_SaysNothing()
    {
        // Arrange: an administrator's reset, and a reset of an account whose sign-ins aren't paused.
        await CreateUserAsync();
        var notifier = new RecordingNotifier();

        // Act
        await ResetPasswordAsync(fromEmailedLink: true, notifier);
        await PostCodeAsync(await RequestCodeAsync());
        await ResetPasswordAsync(fromEmailedLink: false, notifier);

        // Assert
        Assert.Empty(notifier.Messages);
        Assert.NotEmpty((await FindAsync()).LoginInfos);
    }

    private Task<bool> ResetPasswordAsync(bool fromEmailedLink, INotifier notifier = null)
        => _harness.InRequestAsync(async services =>
        {
            var account = (User)await services.GetRequiredService<UserManager<IUser>>().FindByIdAsync("user-1");
            var events = new EmailOwnershipPasswordResetEvents(
                _harness.CreateProof(services),
                new PasskeySecondFactor(services.GetRequiredService<UserManager<IUser>>(), services.GetRequiredService<IOptions<TwoFactorOptions>>()),
                new HttpContextAccessor { HttpContext = new DefaultHttpContext() },
                notifier ?? Mock.Of<INotifier>(),
                new FormattingHtmlLocalizer<EmailOwnershipPasswordResetEvents>(),
                NullLogger<EmailOwnershipPasswordResetEvents>.Instance);

            if (fromEmailedLink)
            {
                await events.ResettingPasswordAsync((_, _) => { });
            }

            await events.PasswordResetAsync(new PasswordRecoveryContext(account));

            return true;
        });

    private Task<IActionResult> ValidateLoginAsync(User account, HttpContext httpContext, bool localLoginOff = false, IRoleGrantPolicy roleGrantPolicy = null, bool hasCodePages = true)
        => _harness.InRequestAsync(services => CreateOwnershipLoginEvent(services, httpContext, localLoginOff, roleGrantPolicy, hasCodePages).ValidatingLoginAsync(account));

    private static EmailOwnershipLoginFormEvent CreateOwnershipLoginEvent(IServiceProvider services, HttpContext httpContext, bool localLoginOff, IRoleGrantPolicy roleGrantPolicy = null, bool hasCodePages = true)
    {
        var site = new SiteSettings { SiteName = "Test site" };
        site.Put(new LoginSettings { DisableLocalLogin = localLoginOff });
        var siteService = new Mock<ISiteService>();
        siteService.Setup(s => s.GetSiteSettingsAsync()).ReturnsAsync(site);

        return new(
            Mock.Of<IEmailOwnershipConfirmationPage>(),
            new EmailSignInEligibility(services.GetRequiredService<UserManager<IUser>>(), EmailSignInHarness.SystemRoles(), Options.Create(new EmailSignInOptions()), roleGrantPolicy),
            siteService.Object,
            Mock.Of<INotifier>(),
            EmailSignInHarness.CreatePasswordResetPage(siteService.Object),
            EmailSignInHarness.CreateSignInManagerWithoutExternalLogin(services.GetRequiredService<UserManager<IUser>>()),
            new HttpContextAccessor { HttpContext = httpContext },
            Mock.Of<IHtmlLocalizer<EmailOwnershipLoginFormEvent>>(localizer => localizer[It.IsAny<string>()] == new LocalizedHtmlString("x", "x")),
            NullLogger<EmailOwnershipLoginFormEvent>.Instance,
            hasCodePages ? new EmailCodeSignInPages() : null);
    }

    private Task<string> CreateUserAsync()
        => _harness.CreateUserAsync(new User { UserId = "user-1", UserName = "kate", Email = Email, EmailConfirmed = true, IsEnabled = true });

    private Task<IActionResult> AskForCodeAsync(string email)
        => _harness.InRequestAsync(services => _harness.CreateController(services).Index(new EmailSignInViewModel { Email = email }));

    private async Task<string> RequestCodeAsync()
    {
        var sent = _harness.Sender.Sent.Count;

        await AskForCodeAsync(Email);

        Assert.Equal(sent + 1, _harness.Sender.Sent.Count);

        return _harness.Sender.Sent[^1].Code;
    }

    private Task<IActionResult> PostCodeAsync(string code, string email = Email)
        => _harness.InRequestAsync(services => _harness.CreateController(services).Code(new EmailSignInViewModel { Email = email, Code = code }));

    private static string Wrong(string code)
        => code == "00000000" ? "11111111" : "00000000";

    private Task<User> FindAsync()
        => _harness.InRequestAsync(async services => (User)await services.GetRequiredService<UserManager<IUser>>().FindByIdAsync("user-1"));

    private Task<bool> CheckPasswordAsync(User account)
        => _harness.InRequestAsync(services => services.GetRequiredService<UserManager<IUser>>().CheckPasswordAsync(account, EmailSignInHarness.Password));

    // Keeps the text of each notice, as the page shows it.
    private sealed class RecordingNotifier : INotifier
    {
        public List<string> Messages { get; } = [];

        public ValueTask AddAsync(NotifyType type, LocalizedHtmlString message)
        {
            Messages.Add(System.Net.WebUtility.HtmlDecode(message.Value));

            return ValueTask.CompletedTask;
        }

        public IList<NotifyEntry> List()
            => [];
    }

    private sealed class FormattingHtmlLocalizer<T> : IHtmlLocalizer<T>
    {
        public LocalizedHtmlString this[string name]
            => new(name, name);

        public LocalizedHtmlString this[string name, params object[] arguments]
            => new(name, string.Format(System.Globalization.CultureInfo.InvariantCulture, name, arguments));

        public LocalizedString GetString(string name)
            => new(name, name);

        public LocalizedString GetString(string name, params object[] arguments)
            => new(name, string.Format(System.Globalization.CultureInfo.InvariantCulture, name, arguments));

        public IEnumerable<LocalizedString> GetAllStrings(bool includeParentCultures)
            => [];
    }

    private sealed class RefusingLoginFormEvent : LoginFormEventBase
    {
        public override Task<IActionResult> ValidatingLoginAsync(IUser user)
            => Task.FromResult<IActionResult>(new ForbidResult());
    }
}
