using CrestApps.OrchardCore.Core;
using CrestApps.OrchardCore.Tests.Telephony.Doubles;
using CrestApps.OrchardCore.Users;
using CrestApps.OrchardCore.Users.Core.Services;
using CrestApps.OrchardCore.Users.Services;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using OrchardCore.Users;
using OrchardCore.Users.Models;
using OrchardCore.Users.Services;

namespace CrestApps.OrchardCore.Tests.Modules.Users;

/// <summary>
/// The OpenID server's password grant checks a password with <see cref="IUserService.AuthenticateAsync"/> and raises no
/// login event, so a password the sign-in page holds back got a token there. The user service holds it back too.
/// </summary>
public sealed class HeldCredentialsUserServiceTests
{
    [Fact]
    public async Task AHeldPassword_IsRefused_AndTheCallerIsToldWhy()
    {
        // Arrange
        var account = Account();
        UserCredentialsProof.HoldUnprovedCredentials(account, DateTime.UtcNow);

        // Act
        var (user, errors) = await AuthenticateAsync(account);

        // Assert
        Assert.Null(user);
        Assert.Contains("paused until its owner confirms the email address", Assert.Single(errors), StringComparison.Ordinal);
    }

    [Fact]
    public async Task APasswordThatIsNotHeld_SignsIn()
    {
        // Arrange
        var account = Account();

        // Act
        var (user, errors) = await AuthenticateAsync(account);

        // Assert
        Assert.Same(account, user);
        Assert.Empty(errors);
    }

    [Fact]
    public async Task AWrongPassword_IsNotToldThatTheCredentialsAreHeld()
    {
        // Act
        var (user, errors) = await AuthenticateAsync(null);

        // Assert
        Assert.Null(user);
        Assert.Empty(errors);
    }

    private static User Account()
        => new() { UserId = "user-1", UserName = "pat", Email = "pat@example.test", EmailConfirmed = true, IsEnabled = true, PasswordHash = "hash" };

    // Through the container, as the feature registers it.
    private static async Task<(IUser User, List<string> Errors)> AuthenticateAsync(User account)
    {
        var inner = new Mock<IUserService>();
        inner.Setup(service => service.AuthenticateAsync("pat", "secret", It.IsAny<Action<string, string>>())).ReturnsAsync(account);

        var userManager = new Mock<UserManager<IUser>>(Mock.Of<IUserStore<IUser>>(), null, null, null, null, null, null, null, null);
        userManager.Setup(manager => manager.GetRolesAsync(It.IsAny<IUser>())).ReturnsAsync([]);

        var services = new ServiceCollection();
        services.AddScoped(_ => inner.Object);
        services.AddSingleton(EmailSignInHarness.CreateSiteService());
        userManager.Setup(manager => manager.HasPasswordAsync(It.IsAny<IUser>())).ReturnsAsync(true);
        services.AddSingleton(new EmailSignInEligibility(userManager.Object, EmailSignInHarness.SystemRoles(), Options.Create(new EmailSignInOptions())));
        services.AddSingleton(typeof(IStringLocalizer<>), typeof(PassThroughStringLocalizer<>));
        services.AddSingleton(typeof(ILogger<>), typeof(NullLogger<>));

        var startup = new HeldCredentialsStartup();
        startup.ConfigureServices(services);

        await using var provider = services.BuildServiceProvider();
        await using var scope = provider.CreateAsyncScope();
        var errors = new List<string>();
        var user = await scope.ServiceProvider.GetRequiredService<IUserService>().AuthenticateAsync("pat", "secret", (_, message) => errors.Add(message));

        Assert.Equal(ServiceDecorators.Order, startup.Order);

        return (user, errors);
    }
}
