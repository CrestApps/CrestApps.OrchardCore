using System.Diagnostics;
using System.Reflection;
using CrestApps.OrchardCore.Users.Controllers;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ApplicationParts;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Mvc.Localization;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using OrchardCore.Entities;
using OrchardCore.Settings;
using OrchardCore.Users.Models;

namespace CrestApps.OrchardCore.Tests.Modules.Users;

/// <summary>
/// #1800: the messages after an address is confirmed told users to set a new password with 'Forgot your password?' on sites
/// whose login page doesn't offer it, or where the new password signs nobody in. They name an administrator there. Both
/// controllers run over Orchard Core's user store on SQLite.
/// </summary>
public sealed class PasswordResetPageTests
{
    private const string Email = "pat@example.test";
    private const string Reset = "set a new password with \"Forgot your password?\".";
    private const string Administrator = "contact an administrator.";

    /// <summary>
    /// The sites the messages are shown on, and whether the login page of each offers the reset.
    /// </summary>
    public static TheoryData<bool, bool, int, bool, string> Sites => new()
    {
        // Whether the Users Reset Password feature is on, whether users may reset, how many external providers there are,
        // and whether the login page goes to the only one by itself.
        { true, true, 0, false, Reset },
        { true, false, 0, false, Administrator },
        { false, true, 0, false, Administrator },
        { true, true, 1, false, Reset },
        { true, true, 1, true, Administrator },
        { true, true, 2, true, Reset },
        { true, true, 0, true, Reset },
    };

    [Theory]
    [MemberData(nameof(Sites))]
    public async Task SigningInWithACode_NamesTheReset_OnlyWhereTheLoginPageOffersIt(bool hasFeature, bool mayReset, int providers, bool goesToTheOnlyProvider, string expected)
    {
        // Arrange
        await using var harness = await CreateSiteAsync(hasFeature, mayReset, providers, goesToTheOnlyProvider);
        var code = await AskToSignInAsync(harness);

        // Act
        await harness.InRequestAsync(services => harness.CreateController(services).Code(new EmailSignInViewModel { Email = Email, Code = code }));

        // Assert
        Assert.Equal(
            "Your email address is confirmed. The password and other sign-ins added to this account before it was confirmed were removed, because they may not have been yours. Sign in with a code next time, or " + expected,
            Message(harness));
    }

    [Theory]
    [MemberData(nameof(Sites))]
    public async Task ConfirmingTheAddress_NamesTheReset_OnlyWhereTheLoginPageOffersIt(bool hasFeature, bool mayReset, int providers, bool goesToTheOnlyProvider, string expected)
    {
        // Arrange
        await using var harness = await CreateSiteAsync(hasFeature, mayReset, providers, goesToTheOnlyProvider);
        var code = await AskToConfirmAsync(harness);

        // Act
        await harness.InRequestAsync(services => harness.CreateConfirmController(services, "user-1").ConfirmCode(new EmailSignInViewModel { Code = code }));

        // Assert
        Assert.Equal(
            "Your email address is confirmed. The password and other sign-ins this account had before were removed: sign in with a code, or " + expected,
            Message(harness));
    }

    /// <summary>
    /// Both pages are gone with local sign-in, so neither message shows, even when the code was asked for before.
    /// </summary>
    [Fact]
    public async Task WithLocalLoginOff_NeitherMessageIsShown()
    {
        // Arrange
        await using var signingIn = await CreateSiteAsync(hasFeature: true, mayReset: true, providers: 1, goesToTheOnlyProvider: false);
        var signInCode = await AskToSignInAsync(signingIn);
        signingIn.SiteService = CreateSiteService(mayReset: true, disableLocalLogin: true);
        await using var confirming = await CreateSiteAsync(hasFeature: true, mayReset: true, providers: 1, goesToTheOnlyProvider: false);
        var confirmCode = await AskToConfirmAsync(confirming);
        confirming.SiteService = CreateSiteService(mayReset: true, disableLocalLogin: true);

        // Act
        var signedIn = await signingIn.InRequestAsync(services => signingIn.CreateController(services).Code(new EmailSignInViewModel { Email = Email, Code = signInCode }));
        var confirmed = await confirming.InRequestAsync(services => confirming.CreateConfirmController(services, "user-1").ConfirmCode(new EmailSignInViewModel { Code = confirmCode }));

        // Assert
        Assert.IsType<NotFoundResult>(signedIn);
        Assert.IsType<NotFoundResult>(confirmed);
        Assert.Empty(signingIn.Notifier.Entries);
        Assert.Empty(confirming.Notifier.Entries);
    }

    /// <summary>
    /// The page is found from the pages of Orchard Core's Users module, such as the login page, and from this module's own,
    /// with ASP.NET Core's own routing: a route is looked up in the area of the request unless the link names another one.
    /// </summary>
    [Theory]
    [InlineData("OrchardCore.Users", "Account", "Login")]
    [InlineData("CrestApps.OrchardCore.Users", "EmailOwnership", "ConfirmCode")]
    [InlineData("CrestApps.OrchardCore.Users", "EmailSignIn", "Code")]
    public async Task GetUrlAsync_FindsThePage_FromThePagesOfBothModules(string area, string controller, string action)
    {
        // Arrange
        await using var services = CreateRouting();
        var page = EmailSignInHarness.CreatePasswordResetPage(CreateSiteService(mayReset: true, disableLocalLogin: false), services.GetRequiredService<LinkGenerator>());
        var httpContext = new DefaultHttpContext { RequestServices = services };
        httpContext.Request.PathBase = "/shop";
        httpContext.Request.RouteValues = new RouteValueDictionary { ["area"] = area, ["controller"] = controller, ["action"] = action };

        // Act
        var url = await page.GetUrlAsync(httpContext);

        // Assert
        Assert.Equal("/shop/ForgotPassword", url);
    }

    // The route as Orchard Core's Users Reset Password feature maps it.
    private static ServiceProvider CreateRouting()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton(new DiagnosticListener("Tests"));
        services.AddControllers().ConfigureApplicationPartManager(manager =>
        {
            manager.ApplicationParts.Clear();
            manager.FeatureProviders.Add(new ResetPageFeature());
        });

        var provider = services.BuildServiceProvider();

        new ApplicationBuilder(provider)
            .UseRouting()
            .UseEndpoints(endpoints => endpoints.MapAreaControllerRoute("ForgotPassword", "OrchardCore.Users", "ForgotPassword", new { controller = "ResetPassword", action = nameof(ResetPasswordController.ForgotPassword) }));

        return provider;
    }

    private static string Message(EmailSignInHarness harness)
        => Assert.IsType<LocalizedHtmlString>(Assert.Single(harness.Notifier.Entries).Message).Value;

    private static async Task<EmailSignInHarness> CreateSiteAsync(bool hasFeature, bool mayReset, int providers, bool goesToTheOnlyProvider)
    {
        var harness = await EmailSignInHarness.CreateAsync(services => services
            .Configure<ExternalLoginOptions>(options => options.UseExternalProviderIfOnlyOneDefined = goesToTheOnlyProvider));

        harness.SiteService = CreateSiteService(mayReset, disableLocalLogin: false);
        harness.ForgotPasswordUrl = hasFeature ? "/ForgotPassword" : null;
        harness.ExternalProviders.AddRange(Enumerable.Range(1, providers).Select(provider => new AuthenticationScheme("Provider" + provider, "Provider " + provider, typeof(IAuthenticationHandler))));

        return harness;
    }

    private static ISiteService CreateSiteService(bool mayReset, bool disableLocalLogin)
    {
        var site = new SiteSettings { SiteName = "Test site" };

        site.Put(new ResetPasswordSettings { AllowResetPassword = mayReset });
        site.Put(new LoginSettings { DisableLocalLogin = disableLocalLogin });

        return Mock.Of<ISiteService>(siteService => siteService.GetSiteSettingsAsync() == Task.FromResult<ISite>(site));
    }

    // A site that requires a confirmed address, so the code removes the password somebody registered with.
    private static async Task<string> AskToSignInAsync(EmailSignInHarness harness)
    {
        harness.Registration.UsersMustValidateEmail = true;
        await harness.CreateUserAsync(new User { UserId = "user-1", UserName = "pat", Email = Email, EmailConfirmed = false, IsEnabled = true }, withLogin: false);
        await harness.InRequestAsync(services => harness.CreateController(services).Index(new EmailSignInViewModel { Email = Email }));

        return Assert.Single(harness.Sender.Sent).Code;
    }

    private static async Task<string> AskToConfirmAsync(EmailSignInHarness harness)
    {
        await harness.CreateUserAsync(new User { UserId = "user-1", UserName = "pat", Email = Email, EmailConfirmed = true, IsEnabled = true }, withLogin: false);
        await harness.InRequestAsync(services => harness.CreateConfirmController(services, "user-1").Confirm(new EmailSignInViewModel()));

        return Assert.Single(harness.Sender.Sent).Code;
    }

    private sealed class ResetPageFeature : IApplicationFeatureProvider<ControllerFeature>
    {
        public void PopulateFeature(IEnumerable<ApplicationPart> parts, ControllerFeature feature)
            => feature.Controllers.Add(typeof(ResetPasswordController).GetTypeInfo());
    }

    [Area("OrchardCore.Users")]
    private sealed class ResetPasswordController : ControllerBase
    {
        public OkResult ForgotPassword() => Ok();
    }
}
