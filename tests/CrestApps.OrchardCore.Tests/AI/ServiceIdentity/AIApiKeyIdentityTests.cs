using System.Security.Claims;
using CrestApps.Core.AI.Profiles;
using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.AI.Core;
using CrestApps.OrchardCore.AI.Core.ApiKeys;
using CrestApps.OrchardCore.AI.Core.ServiceIdentity;
using CrestApps.OrchardCore.AI.Drivers;
using CrestApps.OrchardCore.AI.ViewModels;
using CrestApps.OrchardCore.Tests.Agent.AIModels;
using CrestApps.OrchardCore.Tests.Doubles;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Localization;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using OrchardCore;
using OrchardCore.DisplayManagement.Notify;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Tests.AI.ServiceIdentity;

/// <summary>
/// An AI API key signs in a caller that holds exactly what the key may do. A browser key, which is public, acts as a
/// visitor; a server key acts as its roles that a service identity may act as. Before, both got the Authenticated role's
/// permissions, and a user with only "Manage AI API keys" could give a key the Administrator role.
/// </summary>
public sealed class AIApiKeyIdentityTests
{
    [Fact]
    public async Task AServerKey_HoldsItsRolesPermissions_NotTheAuthenticatedRoles()
    {
        // Arrange
        var services = AIServiceIdentityTests.CreateServices();
        var authorization = services.GetRequiredService<IAuthorizationService>();
        var key = new AIApiKey { ItemId = "k1", Name = "Ops", Kind = AIApiKeyKind.Server, Roles = ["Notifier", "Support"] };

        // Act
        var user = AIApiKeys.CreatePrincipal(key, await AIApiKeys.GetUsableRolesAsync(key, services.GetRequiredService<AIServiceIdentityRoles>()));

        // Assert
        Assert.True(await authorization.AuthorizeAsync(user, AIServiceIdentityTests.SendNotifications));
        Assert.True(await authorization.AuthorizeAsync(user, AIServiceIdentityTests.ManageOrders));
        Assert.True(await authorization.AuthorizeAsync(user, AIServiceIdentityTests.ViewCatalog));
        Assert.False(await authorization.AuthorizeAsync(user, AIServiceIdentityTests.ViewOrders));
        Assert.Equal(AIToolCallerTrust.Service, AIToolCaller.FromPrincipal(user).Trust);
    }

    /// <summary>
    /// Verifies that a server key never acts as the Administrator role, a role with a security-critical permission or one
    /// that runs the site, even when it was saved with one: those roles are left out.
    /// </summary>
    [Fact]
    public async Task AServerKey_NeverActsAsARoleAServiceIdentityMayNotUse()
    {
        // Arrange
        var services = AIServiceIdentityTests.CreateServices();
        var authorization = services.GetRequiredService<IAuthorizationService>();
        var key = new AIApiKey { ItemId = "k1", Name = "Ops", Kind = AIApiKeyKind.Server, Roles = ["Administrator", "UserAdmins", "KeyKeepers", "Notifier"] };

        // Act
        var roles = await AIApiKeys.GetUsableRolesAsync(key, services.GetRequiredService<AIServiceIdentityRoles>());
        var user = AIApiKeys.CreatePrincipal(key, roles);

        // Assert
        Assert.Equal(["Notifier"], roles);
        Assert.False(await authorization.AuthorizeAsync(user, AIServiceIdentityTests.ManageUsers));
        Assert.True(await authorization.AuthorizeAsync(user, AIServiceIdentityTests.SendNotifications));
    }

    [Fact]
    public async Task AServerKeyWithNoUsableRole_ActsAsAVisitor()
    {
        // Arrange
        var services = AIServiceIdentityTests.CreateServices();
        var authorization = services.GetRequiredService<IAuthorizationService>();
        var key = new AIApiKey { ItemId = "k1", Name = "Ops", Kind = AIApiKeyKind.Server, Roles = ["Administrator"] };

        // Act
        var user = AIApiKeys.CreatePrincipal(key, await AIApiKeys.GetUsableRolesAsync(key, services.GetRequiredService<AIServiceIdentityRoles>()));

        // Assert
        Assert.Equal([OrchardCoreConstants.Roles.Anonymous], AIServiceIdentityPrincipals.GetGrantingRoles(user));
        Assert.False(await authorization.AuthorizeAsync(user, AIServiceIdentityTests.ViewOrders));
        Assert.True(await authorization.AuthorizeAsync(user, AIServiceIdentityTests.ViewCatalog));
    }

    /// <summary>
    /// Verifies that a browser key, whose secret is public in a page, holds only what visitors may do, whatever roles
    /// were saved on it.
    /// </summary>
    [Fact]
    public async Task ABrowserKey_HoldsOnlyWhatVisitorsMay()
    {
        // Arrange
        var services = AIServiceIdentityTests.CreateServices();
        var authorization = services.GetRequiredService<IAuthorizationService>();
        var key = new AIApiKey { ItemId = "k2", Name = "Widget", Kind = AIApiKeyKind.Browser, Roles = ["Notifier"] };

        // Act
        var roles = await AIApiKeys.GetUsableRolesAsync(key, services.GetRequiredService<AIServiceIdentityRoles>());
        var user = AIApiKeys.CreatePrincipal(key, ["Notifier"]);

        // Assert
        Assert.Empty(roles);
        Assert.False(await authorization.AuthorizeAsync(user, AIServiceIdentityTests.ViewOrders));
        Assert.False(await authorization.AuthorizeAsync(user, AIServiceIdentityTests.SendNotifications));
        Assert.True(await authorization.AuthorizeAsync(user, AIServiceIdentityTests.ViewCatalog));
    }

    [Fact]
    public void ManagingAIApiKeys_IsSecurityCritical()
        => Assert.True(AIPermissions.ManageAIApiKeys.IsSecurityCritical);

    [Theory]
    [InlineData("Notifier", true)]
    [InlineData("Support", false)]
    [InlineData("Administrator", false)]
    [InlineData("KeyKeepers", false)]
    public async Task TheKeyEditor_SavesOnlyARoleTheEditorMayChoose(string role, bool saves)
    {
        // Arrange: the editor holds Send notifications and View orders, not Manage orders, which Support holds.
        var key = new AIApiKey { Kind = AIApiKeyKind.Server };
        var driver = CreateDriver();
        var context = PostedFormUpdateModel.CreateContext(Post(role), isNew: true);

        // Act
        await driver.UpdateAsync(key, context);

        // Assert
        Assert.Equal(saves, context.Updater.ModelState.IsValid);
    }

    [Fact]
    public async Task TheKeyEditor_KeepsARoleSavedBySomeoneWithMoreAccess()
    {
        // Arrange
        var key = new AIApiKey { ItemId = "k1", Name = "Ops", Kind = AIApiKeyKind.Server, Roles = ["Support"], Scopes = [AIApiKeys.Scopes.Profiles] };
        var driver = CreateDriver();
        var context = PostedFormUpdateModel.CreateContext(Post("Support"));

        // Act
        await driver.UpdateAsync(key, context);

        // Assert
        Assert.True(context.Updater.ModelState.IsValid);
    }

    /// <summary>
    /// Verifies that someone who may not choose a key's saved role can restrict the key, but not let it do more.
    /// </summary>
    [Theory]
    [InlineData("nothing", true)]
    [InlineData("disable", true)]
    [InlineData("shorten", true)]
    [InlineData("enable", false)]
    [InlineData("extend", false)]
    [InlineData("never expires", false)]
    [InlineData("add an area", false)]
    [InlineData("extend, and remove the role", true)]
    public async Task TheKeyEditor_DoesNotLetAKeyDoMore_WhenItActsAsARoleTheEditorMayNotChoose(string change, bool saves)
    {
        // Arrange: the editor may choose Notifier, but not Support.
        var expires = new DateTime(2030, 1, 10, 0, 0, 0, DateTimeKind.Utc);
        var key = new AIApiKey
        {
            ItemId = "k1",
            Name = "Ops",
            Kind = AIApiKeyKind.Server,
            Enabled = change != "enable",
            ExpiresUtc = expires,
            Roles = ["Support"],
            Scopes = [AIApiKeys.Scopes.Profiles],
        };
        var posted = Post(change == "extend, and remove the role" ? "Notifier" : "Support");
        posted.Enabled = change != "disable";
        posted.Expires = change switch
        {
            "shorten" => expires.AddDays(-1),
            "extend" or "extend, and remove the role" => expires.AddDays(1),
            "never expires" => null,
            _ => expires,
        };
        posted.Scopes = change == "add an area" ? [AIApiKeys.Scopes.Profiles, AIApiKeys.Scopes.Chat] : [AIApiKeys.Scopes.Profiles];
        var context = PostedFormUpdateModel.CreateContext(posted);

        // Act
        await CreateDriver().UpdateAsync(key, context);

        // Assert
        Assert.Equal(saves, context.Updater.ModelState.IsValid);
    }

    private static AIApiKeyViewModel Post(string role)
        => new()
        {
            Name = "Ops",
            Kind = AIApiKeyKind.Server,
            Enabled = true,
            Scopes = [AIApiKeys.Scopes.Profiles],
            Roles = [role],
        };

    private static ILocalClock UtcClock()
    {
        var clock = new Mock<ILocalClock>();
        clock.Setup(c => c.ConvertToUtcAsync(It.IsAny<DateTime>())).ReturnsAsync((DateTime local) => DateTime.SpecifyKind(local, DateTimeKind.Utc));

        return clock.Object;
    }

    private static AIApiKeyDisplayDriver CreateDriver()
    {
        var services = AIServiceIdentityTests.CreateServices();
        var editor = new ClaimsPrincipal(AIServiceIdentityTests.Editor().Identities);

        return new AIApiKeyDisplayDriver(
            services.GetRequiredService<AIServiceIdentityRoles>(),
            new HttpContextAccessor { HttpContext = new DefaultHttpContext { User = editor, RequestServices = services } },
            Mock.Of<IAIProfileManager>(),
            services.GetRequiredService<IAuthorizationService>(),
            UtcClock(),
            Mock.Of<INotifier>(),
            Microsoft.Extensions.Options.Options.Create(new AIToolDefinitionOptions()),
            new PassThroughStringLocalizer<AIApiKeyDisplayDriver>(),
            Mock.Of<IHtmlLocalizer<AIApiKeyDisplayDriver>>());
    }
}
