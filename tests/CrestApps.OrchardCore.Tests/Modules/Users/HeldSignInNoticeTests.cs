using System.Security.Claims;
using System.Text.Encodings.Web;
using CrestApps.OrchardCore.Tests.Doubles;
using CrestApps.OrchardCore.Tests.Telephony.Doubles;
using CrestApps.OrchardCore.Users.Core.Services;
using CrestApps.OrchardCore.Users.Services;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Localization;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using OrchardCore.DisplayManagement.Notify;
using OrchardCore.Entities;
using OrchardCore.Settings;
using OrchardCore.Users;
using OrchardCore.Users.Models;

namespace CrestApps.OrchardCore.Tests.Modules.Users;

/// <summary>
/// What someone who signs in with paused sign-ins is told to do (#1788): only what the site lets them do. Nothing is
/// e-mailed by the refusal, so the notice never says that something was; it links to Orchard Core's page that e-mails a
/// reset link where that gets the owner back in, and names only an administrator elsewhere.
/// </summary>
public sealed class HeldSignInNoticeTests
{
    private const string Paused = "This account's password and other sign-ins are paused until its owner confirms the email address. ";

    private const string ResetOrAdministrator = Paused + "If that's you, <a href=\"/shop/ForgotPassword\" class=\"text-reset\">reset your password by email</a>, or contact an administrator.";

    private const string AdministratorOnly = Paused + "If that's you, contact an administrator.";

    // The page is there when the Users Reset Password feature is on, which maps its route, and its setting allows it. With
    // local sign-in off, the page is there too, but the login page doesn't show the password form and the reset removes the
    // external login the owner uses, so only an administrator helps. Whether codes are on changes nothing about it.
    [Theory]
    [InlineData(true, true, true, true)]
    [InlineData(true, true, true, false)]
    [InlineData(true, true, false, true)]
    [InlineData(true, true, false, false)]
    [InlineData(true, false, true, true)]
    [InlineData(true, false, true, false)]
    [InlineData(true, false, false, true)]
    [InlineData(true, false, false, false)]
    [InlineData(false, true, true, true)]
    [InlineData(false, true, true, false)]
    [InlineData(false, true, false, true)]
    [InlineData(false, true, false, false)]
    [InlineData(false, false, true, true)]
    [InlineData(false, false, true, false)]
    [InlineData(false, false, false, true)]
    [InlineData(false, false, false, false)]
    public async Task ARefusalACodeCannotHelpWith_NamesTheResetPageOnlyWhereANewPasswordSignsIn(bool resetFeature, bool allowReset, bool codeFeature, bool localLoginOff)
    {
        // Arrange: with the code feature on and local sign-in allowed, two-factor sign-in is what keeps a code out.
        var site = new HeldSite { ResetFeature = resetFeature, AllowReset = allowReset, CodeFeature = codeFeature, LocalLoginOff = localLoginOff, TwoFactor = codeFeature && !localLoginOff };

        // Act
        var (result, type, notice) = await site.RefuseAsync();

        // Assert
        Assert.Equal("Login", Assert.IsType<RedirectToRouteResult>(result).RouteName);
        Assert.Equal(NotifyType.Error, type);
        Assert.Equal(resetFeature && allowReset && !localLoginOff ? ResetOrAdministrator : AdministratorOnly, notice);
    }

    // With one external provider and the automatic redirect to it, the login page sends everybody to the provider. A reset
    // unlinks the provider, so an owner whose provider reports another address comes back as a new user, and finds nowhere to
    // type the new password. With two providers, or without the redirect, a normal visit shows the password form.
    [Theory]
    [InlineData(true, 1, false)]
    [InlineData(true, 2, true)]
    [InlineData(false, 1, true)]
    public async Task ARefusal_OffersNoReset_WhereTheLoginPageGoesToTheOnlyProvider(bool automaticRedirect, int providers, bool offersReset)
    {
        // Arrange
        var site = new HeldSite { ResetFeature = true, AllowReset = true, AutomaticRedirect = automaticRedirect, Providers = providers };

        // Act
        var (_, _, notice) = await site.RefuseAsync();

        // Assert
        Assert.Equal(offersReset ? ResetOrAdministrator : AdministratorOnly, notice);
    }

    // On a site with one external provider and the automatic redirect to it, the login page challenges the provider again at
    // once unless it is told the sign-in failed. The browser went round until it gave up, and nobody saw the notice.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ARefusal_KeepsTheLoginPageFromChallengingTheOnlyProviderAgain(bool localLoginOff)
    {
        // Arrange
        var site = new HeldSite { ResetFeature = true, AllowReset = true, LocalLoginOff = localLoginOff };

        // Act
        var (result, _, _) = await site.RefuseAsync();

        // Assert
        var redirect = Assert.IsType<RedirectToRouteResult>(result);
        Assert.Equal("Login", redirect.RouteName);
        Assert.Equal(true, redirect.RouteValues?["externalLoginError"]);
    }

    // A reset doesn't take the only second factor of an account, and doesn't end its hold then.
    [Fact]
    public async Task AnAccountWhoseOnlySecondFactorIsAPasskey_IsSentToAnAdministrator()
    {
        // Arrange
        var site = new HeldSite { ResetFeature = true, AllowReset = true, CodeFeature = true, TwoFactor = true, Passkey = true };

        // Act
        var (_, _, notice) = await site.RefuseAsync();

        // Assert
        Assert.Equal(AdministratorOnly, notice);
    }

    // Orchard Core finds an account by the address an external login reports, and then asks for the account's password to link
    // the two. The notice comes once the sign-in shows a credential of the account: the password, or a login it has already.
    [Theory]
    [InlineData(true, true)]
    [InlineData(false, false)]
    public async Task AnExternalLogin_IsToldOnlyWhenItIsLinkedToTheAccount(bool linked, bool told)
    {
        // Arrange
        var site = new HeldSite { ResetFeature = true, AllowReset = true, Providers = 1, ExternalLogin = true, Linked = linked };

        // Act
        var (result, notices) = await site.SignInAsync();

        // Assert
        Assert.Equal(told, result is RedirectToRouteResult);
        Assert.Equal(told ? 1 : 0, notices.Count);
    }

    // The provider's cookie can still be there when the password is typed on the login page.
    [Fact]
    public async Task APasswordSignIn_IsRefused_WithAnExternalLoginBesideIt()
    {
        // Arrange
        var site = new HeldSite { ResetFeature = true, AllowReset = true, Providers = 1, ExternalLogin = true, Action = "Login", Controller = "Account" };

        // Act
        var (result, notices) = await site.SignInAsync();

        // Assert
        Assert.IsType<RedirectToRouteResult>(result);
        Assert.Single(notices);
    }

    [Theory]
    [InlineData(true, true)]
    [InlineData(true, false)]
    [InlineData(false, false)]
    public async Task ARefusalACodeCanHelpWith_SendsTheUserToAskForACode_WhateverTheResetSettings(bool resetFeature, bool allowReset)
    {
        // Arrange
        var site = new HeldSite { ResetFeature = resetFeature, AllowReset = allowReset, CodeFeature = true };

        // Act
        var (result, type, notice) = await site.RefuseAsync();

        // Assert
        Assert.Equal("EmailSignIn", Assert.IsType<RedirectToRouteResult>(result).RouteName);
        Assert.Equal(NotifyType.Warning, type);
        Assert.DoesNotContain("ForgotPassword", notice, StringComparison.Ordinal);
    }

    /// <summary>
    /// A site with a held account, its login event made by dependency injection as the feature's startup does.
    /// </summary>
    private sealed class HeldSite
    {
        public bool ResetFeature { get; init; }

        public bool AllowReset { get; init; }

        public bool CodeFeature { get; init; }

        public bool LocalLoginOff { get; init; }

        public bool TwoFactor { get; init; }

        public bool Passkey { get; init; }

        public bool AutomaticRedirect { get; init; }

        public int Providers { get; init; }

        public bool ExternalLogin { get; init; }

        public bool Linked { get; init; }

        public string Controller { get; init; } = "ExternalAuthentications";

        public string Action { get; init; } = "ExternalLoginCallback";

        public async Task<(IActionResult Result, NotifyType Type, string Notice)> RefuseAsync()
        {
            var (result, notices) = await SignInAsync();
            var (type, notice) = Assert.Single(notices);

            return (result, type, notice);
        }

        public async Task<(IActionResult Result, List<(NotifyType Type, string Notice)> Notices)> SignInAsync()
        {
            var account = new User { UserId = "user-1", UserName = "pat", Email = "pat@example.test", EmailConfirmed = true, IsEnabled = true, PasswordHash = "hash", TwoFactorEnabled = TwoFactor };
            UserCredentialsProof.HoldUnprovedCredentials(account, DateTime.UtcNow);

            var users = new Mock<UserManager<IUser>>(Mock.Of<IUserStore<IUser>>(), null, null, null, null, null, null, null, null);
            users.Setup(manager => manager.HasPasswordAsync(account)).ReturnsAsync(true);
            users.Setup(manager => manager.GetTwoFactorEnabledAsync(account)).ReturnsAsync(TwoFactor);

            if (Passkey)
            {
                account.Passkeys.Add(new UserPasskey { CredentialId = [1], Name = "Passkey", CreatedUtc = DateTime.UtcNow });
                users.Setup(manager => manager.GetValidTwoFactorProvidersAsync(account)).ReturnsAsync([UserConstants.PasskeyTwoFactorProvider]);
            }

            var site = new SiteSettings { SiteName = "Test site" };
            site.Put(new LoginSettings { DisableLocalLogin = LocalLoginOff });
            site.Put(new ResetPasswordSettings { AllowResetPassword = AllowReset });

            var siteService = new Mock<ISiteService>();
            siteService.Setup(service => service.GetSiteSettingsAsync()).ReturnsAsync(site);

            var notices = new List<(NotifyType Type, LocalizedHtmlString Message)>();
            var notifier = new Mock<INotifier>();
            notifier.Setup(service => service.AddAsync(It.IsAny<NotifyType>(), It.IsAny<LocalizedHtmlString>()))
                .Callback((NotifyType type, LocalizedHtmlString message) => notices.Add((type, message)))
                .Returns(ValueTask.CompletedTask);

            var signIn = new Mock<SignInManager<IUser>>(users.Object, Mock.Of<IHttpContextAccessor>(), Mock.Of<IUserClaimsPrincipalFactory<IUser>>(), null, null, null, null);
            signIn.Setup(manager => manager.GetExternalAuthenticationSchemesAsync())
                .ReturnsAsync([.. Enumerable.Range(1, Providers).Select(number => new AuthenticationScheme($"Provider{number}", $"Provider {number}", typeof(IAuthenticationHandler)))]);

            // A tenant with a URL prefix, whose links keep it. Only the Reset password feature maps the route.
            var httpContext = new DefaultHttpContext();
            httpContext.Request.PathBase = "/shop";

            if (ExternalLogin)
            {
                httpContext.Request.RouteValues = new RouteValueDictionary { ["area"] = "OrchardCore.Users", ["controller"] = Controller, ["action"] = Action };
                signIn.Setup(manager => manager.GetExternalLoginInfoAsync(null))
                    .ReturnsAsync(new ExternalLoginInfo(new ClaimsPrincipal(new ClaimsIdentity("Provider1")), "Provider1", "key-1", "Provider 1"));

                // Orchard Core's lookup decides, so a key the database takes for the same is linked too.
                account.LoginInfos.Add(new UserLoginInfo("Provider1", Linked ? "KEY-1" : "key-2", "Provider 1"));
                users.Setup(manager => manager.FindByLoginAsync("Provider1", "key-1")).ReturnsAsync(Linked ? account : null);
            }

            var services = new ServiceCollection();
            services.AddSingleton(Mock.Of<IEmailOwnershipConfirmationPage>());
            services.AddSingleton(new EmailSignInEligibility(users.Object, EmailSignInHarness.SystemRoles(), Options.Create(new EmailSignInOptions())));
            services.AddSingleton(siteService.Object);
            services.AddSingleton(notifier.Object);
            services.AddSingleton(signIn.Object);
            services.AddSingleton<IOptionsMonitor<ExternalLoginOptions>>(new TestOptionsMonitor<ExternalLoginOptions>(new ExternalLoginOptions { UseExternalProviderIfOnlyOneDefined = AutomaticRedirect }));
            services.AddSingleton<IHttpContextAccessor>(new HttpContextAccessor { HttpContext = httpContext });
            services.AddSingleton<IHtmlLocalizer<EmailOwnershipLoginFormEvent>>(new PassThroughHtmlLocalizer<EmailOwnershipLoginFormEvent>());
            services.AddSingleton<ILogger<EmailOwnershipLoginFormEvent>>(NullLogger<EmailOwnershipLoginFormEvent>.Instance);
            services.AddScoped<PasswordResetPage>();
            services.AddScoped<PasskeySecondFactor>();
            services.AddSingleton(users.Object);
            services.Configure<TwoFactorOptions>(options => options.Providers.Add(UserConstants.PasskeyTwoFactorProvider));
            services.AddSingleton<LinkGenerator>(new TemplateLinkGenerator((name, values) => ResetFeature && name == "ForgotPassword" && (string)values["area"] == "OrchardCore.Users" ? "/ForgotPassword" : null));

            if (CodeFeature)
            {
                services.AddSingleton<EmailCodeSignInPages>();
            }

            await using var provider = services.BuildServiceProvider();

            var result = await ActivatorUtilities.CreateInstance<EmailOwnershipLoginFormEvent>(provider).ValidatingLoginAsync(account);

            return (result, [.. notices.Select(notice => (notice.Type, ToHtml(notice.Message)))]);
        }

        private static string ToHtml(LocalizedHtmlString message)
        {
            using var html = new StringWriter();
            message.WriteTo(html, HtmlEncoder.Default);

            return html.ToString();
        }
    }
}
