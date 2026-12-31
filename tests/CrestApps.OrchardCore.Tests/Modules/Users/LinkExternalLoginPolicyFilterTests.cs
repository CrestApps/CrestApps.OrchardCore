using System.Reflection;
using System.Security.Claims;
using CrestApps.OrchardCore.Users.Filters;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.ApplicationModels;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Routing;
using Moq;
using OrchardCore.Users;
using OrchardCore.Users.Controllers;
using OrchardCore.Users.Events;
using OrchardCore.Users.Models;
using OrchardCore.Users.ViewModels;

namespace CrestApps.OrchardCore.Tests.Modules.Users;

/// <summary>
/// Orchard Core asks the login policies when an external provider sends the browser back, but not when the form that links
/// the login to an existing account is posted. A password held until the owner confirms the address still signed in when
/// that form was posted directly.
/// </summary>
public sealed class LinkExternalLoginPolicyFilterTests
{
    private const string Email = "victim@example.test";

    private const string Password = "the-password";

    private LinkExternalLoginViewModel _form;

    private readonly User _account = new() { UserId = "user-1", UserName = "victim", Email = Email };

    [Fact]
    public async Task AnAccountALoginPolicyRefuses_IsNotSignedInTo()
    {
        // Arrange
        var refusal = new RedirectToRouteResult("Login", null);

        // Act
        var (result, ran) = await PostAsync(ProviderLogin(ClaimTypes.Email, Email), refusal);

        // Assert
        Assert.Same(refusal, result);
        Assert.False(ran);
    }

    [Fact]
    public async Task TheAddress_IsAlsoReadFromTheShortClaim()
    {
        // Act: some providers name the claim "email", which Orchard Core reads too.
        var (result, ran) = await PostAsync(ProviderLogin("email", Email), new ForbidResult());

        // Assert
        Assert.IsType<ForbidResult>(result);
        Assert.False(ran);
    }

    [Fact]
    public async Task TheLoginPolicies_AreAskedOnceThePasswordIsRight()
    {
        // Act: the action itself refuses a wrong password, and counts it toward the lockout.
        var (result, ran) = await PostAsync(ProviderLogin(ClaimTypes.Email, Email), new ForbidResult(), "not-the-password");

        // Assert
        Assert.Null(result);
        Assert.True(ran);
    }

    // The action checks the password it is given once more, so the first answer decides.
    [Theory]
    [InlineData("not-the-password", "")]
    [InlineData(Password, Password)]
    public async Task TheAction_IsGivenThePassword_OnlyWhenItIsRight(string typed, string given)
    {
        // Act
        var (_, ran) = await PostAsync(ProviderLogin(ClaimTypes.Email, Email), refusal: null, typed);

        // Assert
        Assert.True(ran);
        Assert.Equal(given, _form.Password);
    }

    [Fact]
    public async Task AFormTheFilterCannotRead_IsRefusedAsBefore()
    {
        // Act
        var (result, ran) = await PostAsync(ProviderLogin(ClaimTypes.Email, Email), new ForbidResult(), password: null, bindForm: false);

        // Assert
        Assert.IsType<ForbidResult>(result);
        Assert.False(ran);
    }

    [Fact]
    public async Task AnAccountNoPolicyRefuses_GoesOnToTheAction()
    {
        // Act
        var (result, ran) = await PostAsync(ProviderLogin(ClaimTypes.Email, Email), refusal: null);

        // Assert
        Assert.Null(result);
        Assert.True(ran);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("nobody@example.test")]
    public async Task ARequestThatNamesNoAccount_GoesOnToTheAction(string email)
    {
        // Act: without the provider's cookie, or for an address no account has, the action itself signs nobody in.
        var (result, ran) = await PostAsync(email is null ? null : ProviderLogin(ClaimTypes.Email, email), new ForbidResult());

        // Assert
        Assert.Null(result);
        Assert.True(ran);
    }

    [Fact]
    public void TheConvention_PutsTheFilterOnOrchardCoresLinkAction_AndOnNoOther()
    {
        // Arrange
        var convention = new LinkExternalLoginPolicyConvention();
        var controllers = typeof(ExternalAuthenticationsController).Assembly.GetExportedTypes()
            .Where(type => !type.IsAbstract && typeof(Controller).IsAssignableFrom(type));

        // Act
        var filtered = controllers
            .SelectMany(type => type.GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly).Where(method => !method.IsSpecialName))
            .Where(method =>
            {
                var action = new ActionModel(method, []) { Controller = new ControllerModel(method.DeclaringType.GetTypeInfo(), []) };
                convention.Apply(action);

                return action.Filters.OfType<TypeFilterAttribute>().Any(filter => filter.ImplementationType == typeof(LinkExternalLoginPolicyFilter));
            })
            .Select(method => $"{method.DeclaringType.Name}.{method.Name}")
            .ToArray();

        // Assert
        Assert.Equal(["ExternalAuthenticationsController.LinkExternalLogin"], filtered);
    }

    private static ExternalLoginInfo ProviderLogin(string claimType, string email)
        => new(new ClaimsPrincipal(new ClaimsIdentity([new Claim(claimType, email)], "Provider")), "Provider", "provider-key", "Provider");

    private async Task<(IActionResult Result, bool Ran)> PostAsync(ExternalLoginInfo login, IActionResult refusal, string password = Password, bool bindForm = true)
    {
        var userManager = new Mock<UserManager<IUser>>(Mock.Of<IUserStore<IUser>>(), null, null, null, null, null, null, null, null);
        userManager.Setup(manager => manager.FindByEmailAsync(Email)).ReturnsAsync(_account);

        var signInManager = new Mock<SignInManager<IUser>>(userManager.Object, Mock.Of<IHttpContextAccessor>(), Mock.Of<IUserClaimsPrincipalFactory<IUser>>(), null, null, null, null);
        signInManager.Setup(manager => manager.GetExternalLoginInfoAsync(null)).ReturnsAsync(login);
        signInManager.Setup(manager => manager.CheckPasswordSignInAsync(_account, It.IsAny<string>(), false))
            .ReturnsAsync((IUser _, string typed, bool _) => typed == Password ? Microsoft.AspNetCore.Identity.SignInResult.Success : Microsoft.AspNetCore.Identity.SignInResult.Failed);

        var allows = new Mock<ILoginFormEvent>();
        var decides = new Mock<ILoginFormEvent>();
        decides.Setup(policy => policy.ValidatingLoginAsync(_account)).ReturnsAsync(refusal);

        var actionContext = new ActionContext(new DefaultHttpContext(), new RouteData(), new ActionDescriptor());
        var context = new ActionExecutingContext(actionContext, [], new Dictionary<string, object>(StringComparer.Ordinal), controller: null);

        if (bindForm)
        {
            context.ActionArguments["model"] = _form = new LinkExternalLoginViewModel { Password = password };
        }

        var ran = false;

        await new LinkExternalLoginPolicyFilter(signInManager.Object, userManager.Object, [allows.Object, decides.Object]).OnActionExecutionAsync(context, () =>
        {
            ran = true;

            return Task.FromResult(new ActionExecutedContext(actionContext, [], controller: null));
        });

        return (context.Result, ran);
    }
}
