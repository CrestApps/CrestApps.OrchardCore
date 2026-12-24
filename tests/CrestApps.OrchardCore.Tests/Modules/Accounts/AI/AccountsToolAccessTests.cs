using System.Security.Claims;
using CrestApps.OrchardCore.Accounts.AI;
using CrestApps.OrchardCore.Accounts.AI.Access;
using CrestApps.OrchardCore.Accounts.Services;
using CrestApps.OrchardCore.Tests.Agent;
using CrestApps.OrchardCore.Tests.AI.Access;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Metadata.Models;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Tests.Modules.Accounts.AI;

/// <summary>
/// Who may call the tools that work on one account: each asks for what the account's page or editor in the admin asks
/// for, on the latest version of the account.
/// </summary>
public sealed class AccountsToolAccessTests
{
    private const string AccountId = "northwind";

    private readonly ContentItem _latest = new() { ContentItemId = AccountId, ContentItemVersionId = "v2", ContentType = "Account", Latest = true };

    private ContentItem _published = new() { ContentItemId = AccountId, ContentItemVersionId = "v1", ContentType = "Account", Published = true };

    /// <summary>
    /// The tool and the permissions it needs, in order, when the account has a published version.
    /// </summary>
    public static TheoryData<string, string> AccountTools => new()
    {
        { GetAccountTool.TheName, "AccessAdminPanel,ListContent,ViewContent" },
        { SaveAccountLocationTool.TheName, "EditContent,PublishContent" },
        { DeleteAccountLocationTool.TheName, "EditContent,PublishContent" },
        { SetAccountTeamTool.TheName, "ManageAccountTeams,EditContent,PublishContent" },
        { SetAccountMembersTool.TheName, "ManageAccountMembers,EditContent,PublishContent" },
    };

    /// <summary>
    /// The tools that change an account.
    /// </summary>
    public static TheoryData<string> EditTools => new()
    {
        SaveAccountLocationTool.TheName,
        DeleteAccountLocationTool.TheName,
        SetAccountTeamTool.TheName,
        SetAccountMembersTool.TheName,
    };

    [Theory]
    [MemberData(nameof(AccountTools))]
    public async Task TheRule_AsksForThePermissionsOfTheAdminPage_OnTheLatestVersion(string toolName, string permissions)
    {
        // Arrange
        using var services = CreateServices();

        // Act
        var decision = await AIToolAccessTestServices.DecideAsync(toolName, services, Arguments());

        // Assert
        Assert.True(decision.IsAllowed);
        Assert.Equal(permissions.Split(','), Checks(services).Select(check => check.Permission));
        Assert.All(Checks(services).Where(check => check.Permission is "ViewContent" or "EditContent" or "PublishContent"), check => Assert.Same(_latest, check.Resource));
    }

    [Theory]
    [MemberData(nameof(AccountTools))]
    public async Task TheRule_RefusesACallerWithoutOneOfThePermissions(string toolName, string permissions)
    {
        foreach (var missing in permissions.Split(','))
        {
            // Arrange
            using var services = CreateServices((permission, _) => permission.Name != missing);

            // Act
            var decision = await AIToolAccessTestServices.DecideAsync(toolName, services, Arguments());

            // Assert
            Assert.False(decision.IsAllowed, $"The call ran without {missing}.");
        }
    }

    [Theory]
    [MemberData(nameof(AccountTools))]
    public async Task TheRule_RefusesAnAccount_OutsideTheOnesTheCallerHoldsThePermissionOn(string toolName, string permissions)
    {
        // Arrange: the caller holds every permission, but the content ones only on another account.
        _ = permissions;

        using var services = CreateServices((_, resource) => resource is null or ContentItem { ContentItemId: "contoso" });

        // Act
        var decision = await AIToolAccessTestServices.DecideAsync(toolName, services, Arguments());

        // Assert
        Assert.False(decision.IsAllowed);
    }

    [Theory]
    [MemberData(nameof(AccountTools))]
    public async Task TheRule_AnswersTheSame_ForAnAccountThatDoesNotExist_AnItemThatIsNoAccount_AndOneTheCallerMayNotUse(string toolName, string permissions)
    {
        // Arrange
        _ = permissions;

        using var allowed = CreateServices();
        using var refused = CreateServices((_, _) => false);

        // Act
        var notAllowed = await AIToolAccessTestServices.DecideAsync(toolName, refused, Arguments());
        var missing = await AIToolAccessTestServices.DecideAsync(toolName, allowed, Arguments("nothing"));
        var lead = await AIToolAccessTestServices.DecideAsync(toolName, allowed, Arguments("lead-1"));

        // Assert
        Assert.False(notAllowed.IsAllowed);
        Assert.False(missing.IsAllowed);
        Assert.False(lead.IsAllowed);
        Assert.Equal(notAllowed.Reason.Replace(AccountId, "nothing", StringComparison.Ordinal), missing.Reason);
        Assert.Equal(notAllowed.Reason.Replace(AccountId, "lead-1", StringComparison.Ordinal), lead.Reason);
    }

    [Theory]
    [MemberData(nameof(AccountTools))]
    public async Task TheRule_SaysThatTheAccountIsMissing_WhenTheCallNamesNone(string toolName, string permissions)
    {
        // Arrange
        _ = permissions;

        using var services = CreateServices();

        // Act
        var decision = await AIToolAccessTestServices.DecideAsync(toolName, services, new() { ["contentItemId"] = " " });

        // Assert
        Assert.False(decision.IsAllowed);
        Assert.Contains("The contentItemId argument is required.", decision.Reason, StringComparison.Ordinal);
    }

    [Theory]
    [MemberData(nameof(EditTools))]
    public async Task ADraft_NeedsNoPermissionToPublish(string toolName)
    {
        foreach (var saveAsDraft in new object[] { true, "true" })
        {
            // Arrange
            using var services = CreateServices((permission, _) => permission.Name != "PublishContent");
            var arguments = Arguments();
            arguments["saveAsDraft"] = saveAsDraft;

            // Act
            var decision = await AIToolAccessTestServices.DecideAsync(toolName, services, arguments);

            // Assert
            Assert.True(decision.IsAllowed);
        }
    }

    [Theory]
    [MemberData(nameof(EditTools))]
    public async Task AnAccountThatWasNeverPublished_NeedsNoPermissionToPublish(string toolName)
    {
        // Arrange
        _published = null;

        using var services = CreateServices((permission, _) => permission.Name != "PublishContent");

        // Act
        var decision = await AIToolAccessTestServices.DecideAsync(toolName, services, Arguments());

        // Assert
        Assert.True(decision.IsAllowed);
    }

    [Theory]
    [InlineData("EditOwn_Account", true)]
    [InlineData("EditOwn_Lead", false)]
    public async Task AUserWhoMayOnlyEditTheirOwnAccounts_MayPickTheToolsThatChangeThem(string held, bool expected)
    {
        // Arrange
        using var services = CreateServices((permission, _) => permission.Name == held);
        var policy = ActivatorUtilities.CreateInstance<EditAccountPolicy>(services);

        // Act & Assert
        Assert.Equal(expected, await policy.CanOfferAsync(new ClaimsPrincipal(new ClaimsIdentity("test"))));
    }

    [Theory]
    [InlineData("ManageAccountMembers,EditOwn_Account", true)]
    [InlineData("ManageAccountMembers", false)]
    [InlineData("EditOwn_Account", false)]
    public async Task PickingTheToolThatSetsTheMembers_NeedsBothPermissions(string held, bool expected)
    {
        // Arrange
        using var services = CreateServices((permission, _) => held.Split(',').Contains(permission.Name));
        var policy = ActivatorUtilities.CreateInstance<EditAccountMembersPolicy>(services);

        // Act & Assert
        Assert.Equal(expected, await policy.CanOfferAsync(new ClaimsPrincipal(new ClaimsIdentity("test"))));
    }

    [Theory]
    [InlineData("ManageAccountTeams,EditOwn_Account", true)]
    [InlineData("ManageAccountTeams", false)]
    [InlineData("EditOwn_Account", false)]
    public async Task PickingTheToolThatSetsTheTeam_NeedsBothPermissions(string held, bool expected)
    {
        // Arrange
        using var services = CreateServices((permission, _) => held.Split(',').Contains(permission.Name));
        var policy = ActivatorUtilities.CreateInstance<EditAccountTeamPolicy>(services);

        // Act & Assert
        Assert.Equal(expected, await policy.CanOfferAsync(new ClaimsPrincipal(new ClaimsIdentity("test"))));
    }

    [Theory]
    [InlineData("Account", true)]
    [InlineData("Partner", false)]
    public async Task ListingAccounts_NeedsToViewTheAccountsOfEveryAccountType(string viewable, bool expected)
    {
        // Arrange
        using var services = CreateServices((permission, resource) => permission.Name == "ListContent" ||
            (permission.Name == "ViewContent" && (resource as ContentItem)?.ContentType == viewable));

        // Act
        var decision = await AIToolAccessTestServices.DecideAsync(ListAccountsTool.TheName, services);

        // Assert
        Assert.Equal(expected, decision.IsAllowed);
    }

    [Fact]
    public async Task ListingAccounts_NeedsToListContent()
    {
        // Arrange
        using var services = CreateServices((permission, _) => permission.Name == "ViewContent");

        // Act
        var decision = await AIToolAccessTestServices.DecideAsync(ListAccountsTool.TheName, services);

        // Assert
        Assert.False(decision.IsAllowed);
    }

    private static Dictionary<string, object> Arguments(string contentItemId = AccountId)
        => new() { ["contentItemId"] = contentItemId };

    private static List<(string Permission, object Resource)> Checks(IServiceProvider services)
        => services.GetRequiredService<FakeAuthorizationService>().Checks;

    private ServiceProvider CreateServices(Func<Permission, object, bool> authorize = null)
    {
        var contentManager = new Mock<IContentManager>();
        contentManager.Setup(manager => manager.GetAsync(AccountId, VersionOptions.Latest)).ReturnsAsync(_latest);
        contentManager.Setup(manager => manager.GetAsync(AccountId, VersionOptions.Published)).ReturnsAsync(_published);
        contentManager.Setup(manager => manager.GetAsync("lead-1", It.IsAny<VersionOptions>())).ReturnsAsync(new ContentItem { ContentItemId = "lead-1", ContentType = "Lead", Latest = true, Published = true });

        var accountTypes = new Mock<IAccountContentTypeProvider>();
        accountTypes.Setup(provider => provider.GetAccountTypesAsync()).ReturnsAsync([new ContentTypeDefinition("Account", "Account")]);
        accountTypes.Setup(provider => provider.IsAccountTypeAsync("Account")).ReturnsAsync(true);

        var services = AgentToolTestContext.CreateServices(authorize: authorize);

        services.AddSingleton(contentManager.Object);
        services.AddSingleton(accountTypes.Object);

        return services.BuildServiceProvider();
    }
}
