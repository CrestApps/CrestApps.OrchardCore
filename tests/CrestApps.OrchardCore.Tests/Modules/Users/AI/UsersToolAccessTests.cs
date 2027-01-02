using System.Security.Claims;
using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.Parties.Services;
using CrestApps.OrchardCore.Tests.Agent;
using CrestApps.OrchardCore.Tests.AI.Access;
using CrestApps.OrchardCore.Users.AI;
using CrestApps.OrchardCore.Users.AI.Access;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using OrchardCore.Security.Permissions;
using OrchardCore.Users;
using OrchardCore.Users.Models;

namespace CrestApps.OrchardCore.Tests.Modules.Users.AI;

/// <summary>
/// Who may call the user tools: the name and avatar tools check the permission to edit users on the user, and the people
/// search checks the permission of every kind it searches.
/// </summary>
public sealed class UsersToolAccessTests
{
    private readonly User _maria = new() { UserId = "user-maria", UserName = "maria", Email = "maria@example.com" };
    private readonly Mock<IPartyDirectory> _directory = new();

    public UsersToolAccessTests()
    {
        _directory.SetupGet(directory => directory.Kinds).Returns(new[] { PartyKinds.User, PartyKinds.Customer, PartyKinds.Account, "Staff" });
    }

    [Theory]
    [InlineData(SetUserDisplayNameTool.TheName, "user-maria", "EditUsers", true)]
    [InlineData(SetUserDisplayNameTool.TheName, " maria ", "EditUsers", true)]
    [InlineData(SetUserDisplayNameTool.TheName, "maria@example.com", "EditUsers", true)]
    [InlineData(SetUserDisplayNameTool.TheName, "user-maria", "ManageMediaContent", false)]
    [InlineData(SetUserAvatarTool.TheName, "user-maria", "EditUsers,ManageMediaContent", true)]
    [InlineData(SetUserAvatarTool.TheName, "user-maria", "EditUsers", false)]
    [InlineData(SetUserAvatarTool.TheName, "user-maria", "ManageMediaContent", false)]
    public async Task ChangingAProfile_NeedsToEditThatUser_AndToManageMediaForTheAvatar(string toolName, string userId, string held, bool expected)
    {
        // Act: the permission to edit is granted on this user only.
        var decision = await DecideAsync(toolName, new() { ["userId"] = userId }, (permission, resource) =>
            held.Split(',').Contains(permission.Name, StringComparer.Ordinal) && (permission.Name != "EditUsers" || ReferenceEquals(resource, _maria)));

        // Assert
        Assert.Equal(expected, decision.IsAllowed);
    }

    [Theory]
    [InlineData(SetUserDisplayNameTool.TheName)]
    [InlineData(SetUserAvatarTool.TheName)]
    public async Task AUserTheCallerMayNotEdit_IsRefusedLikeOneThatDoesNotExist(string toolName)
    {
        // Act: the caller may edit users in general, but not this one, such as an account that is managed somewhere else.
        var notAllowed = await DecideAsync(toolName, new() { ["userId"] = "user-maria" }, (_, resource) => !ReferenceEquals(resource, _maria));
        var missing = await DecideAsync(toolName, new() { ["userId"] = "nobody" }, (_, _) => true);

        // Assert
        Assert.False(notAllowed.IsAllowed);
        Assert.False(missing.IsAllowed);
        Assert.Equal(notAllowed.Reason.Replace("user-maria", "nobody", StringComparison.Ordinal), missing.Reason);
    }

    [Fact]
    public async Task AUserWhoMayEditTheUsersOfOneRole_MayPickTheProfileTools()
    {
        // Arrange: Orchard Core grants the permission on a user then, and not without one.
        await using var services = Build((permission, resource) => permission.Name == "EditUsers" && resource is User);
        var policy = ActivatorUtilities.CreateInstance<EditUserProfilePolicy>(services);

        // Act & Assert
        Assert.True(await policy.CanOfferAsync(new ClaimsPrincipal(new ClaimsIdentity("test"))));
    }

    [Theory]
    [InlineData("User", "SearchUsers", true)]
    [InlineData("customer", "ViewCustomers", true)]
    [InlineData("Staff", "ViewStaff", true)]
    [InlineData("Account", "ListContent", true)]
    [InlineData("Customer", "SearchUsers", false)]
    [InlineData("User", "SomethingElse", false)]
    [InlineData(null, "SearchUsers,ViewCustomers,ListContent,ViewStaff", true)]
    [InlineData(null, "ViewStaff", true)]
    [InlineData(null, "SomethingElse", false)]
    public async Task SearchingPeople_NeedsThePermissionOfTheKindTheCallNames_OrOfAnyKind(string kind, string held, bool expected)
    {
        // Arrange
        var arguments = new Dictionary<string, object> { ["query"] = "north" };

        if (kind is not null)
        {
            arguments["kind"] = kind;
        }

        // Act
        var decision = await DecideAsync(FindPartyTool.TheName, arguments, (permission, _) => held.Split(',').Contains(permission.Name, StringComparer.Ordinal));

        // Assert
        Assert.Equal(expected, decision.IsAllowed);
    }

    [Fact]
    public async Task SearchingPeople_TellsWhichKindsTheCallerMaySearch()
    {
        // Act
        var decision = await DecideAsync(FindPartyTool.TheName, new() { ["query"] = "north", ["kind"] = "Customer" }, (permission, _) => permission.Name is "SearchUsers" or "ViewStaff");

        // Assert
        Assert.False(decision.IsAllowed);
        Assert.Contains("User, Staff", decision.Reason, StringComparison.Ordinal);
        Assert.DoesNotContain("Account", decision.Reason, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("Vendor")]
    [InlineData("Contact")]
    public async Task AKindThatCannotBeSearched_IsLeftToTheTool_WhichSaysSo(string kind)
    {
        // Act: no feature provides contacts here, and no tool searches vendors.
        var decision = await DecideAsync(FindPartyTool.TheName, new() { ["query"] = "north", ["kind"] = kind }, (permission, _) => permission.Name == "SearchUsers");

        // Assert
        Assert.True(decision.IsAllowed);
    }

    private async Task<AIToolAccessDecision> DecideAsync(string toolName, Dictionary<string, object> arguments, Func<Permission, object, bool> authorize)
    {
        await using var services = Build(authorize);

        return await AIToolAccessTestServices.DecideAsync(toolName, services, arguments);
    }

    private ServiceProvider Build(Func<Permission, object, bool> authorize)
    {
        var services = AgentToolTestContext.CreateServices(authorize: authorize);

        var userManager = new Mock<UserManager<IUser>>(Mock.Of<IUserStore<IUser>>(), null, null, null, null, null, null, null, null);
        userManager.Setup(manager => manager.FindByIdAsync(_maria.UserId)).ReturnsAsync(_maria);
        userManager.Setup(manager => manager.FindByNameAsync(_maria.UserName)).ReturnsAsync(_maria);
        userManager.Setup(manager => manager.FindByEmailAsync(_maria.Email)).ReturnsAsync(_maria);

        services.AddSingleton(userManager.Object);
        services.AddSingleton(_directory.Object);
        services.Configure<PartySourceOptions>(options =>
        {
            AddKind(options, PartyKinds.User, "SearchUsers");
            AddKind(options, PartyKinds.Customer, "ViewCustomers");
            AddKind(options, PartyKinds.Account, "ListContent");
            AddKind(options, "Staff", "ViewStaff");
        });

        return services.BuildServiceProvider();
    }

    private static void AddKind(PartySourceOptions options, string kind, string permission)
        => options.Kinds[kind] = new PartyKindDescriptor { Kind = kind, SearchPermission = new Permission(permission) };
}
