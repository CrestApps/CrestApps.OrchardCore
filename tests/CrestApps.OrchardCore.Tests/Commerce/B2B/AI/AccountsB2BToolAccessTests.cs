using System.Security.Claims;
using System.Text.Json.Nodes;
using CrestApps.OrchardCore.Accounts.B2B;
using CrestApps.OrchardCore.Accounts.B2B.AI;
using CrestApps.OrchardCore.Accounts.B2B.AI.Access;
using CrestApps.OrchardCore.Accounts.Services;
using CrestApps.OrchardCore.Tests.Agent;
using CrestApps.OrchardCore.Tests.AI.Access;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Metadata;
using OrchardCore.ContentManagement.Metadata.Models;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Tests.Commerce.B2B.AI;

/// <summary>
/// Who may call the tools that change an account's business buying: they ask for what the Business buying card of the
/// account's editor asks for, on the latest version of the account.
/// </summary>
public sealed class AccountsB2BToolAccessTests
{
    private const string AccountId = "northwind";

    private static readonly string[] _permissions = ["ManageB2BAccounts", "EditContent", "PublishContent"];

    private readonly ContentItem _latest = new() { ContentItemId = AccountId, ContentItemVersionId = "v2", ContentType = "Account", Latest = true };

    private ContentItem _published = new() { ContentItemId = AccountId, ContentItemVersionId = "v1", ContentType = "Account", Published = true };

    /// <summary>
    /// The tools that change an account's business buying.
    /// </summary>
    public static TheoryData<string> EditTools => new()
    {
        SaveB2BAccountSettingsTool.TheName,
        ConfigureB2BPunchoutTool.TheName,
    };

    [Theory]
    [MemberData(nameof(EditTools))]
    public async Task TheRule_AsksForThePermissionsOfTheEditor_OnTheLatestVersion(string toolName)
    {
        // Arrange
        using var services = CreateServices();

        // Act
        var decision = await AIToolAccessTestServices.DecideAsync(toolName, services, Arguments());

        // Assert
        Assert.True(decision.IsAllowed);
        AssertChecked(services, ("ManageB2BAccounts", null), ("EditContent", _latest), ("PublishContent", _latest));
    }

    [Theory]
    [MemberData(nameof(EditTools))]
    public async Task TheRule_RefusesACallerWithoutOneOfThePermissions(string toolName)
    {
        foreach (var missing in _permissions)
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
    [MemberData(nameof(EditTools))]
    public async Task TheRule_RefusesAnAccount_OutsideTheOnesTheCallerMayEdit(string toolName)
    {
        // Arrange
        using var services = CreateServices((_, resource) => resource is null or ContentItem { ContentItemId: "contoso" });

        // Act
        var decision = await AIToolAccessTestServices.DecideAsync(toolName, services, Arguments());

        // Assert
        Assert.False(decision.IsAllowed);
    }

    [Theory]
    [MemberData(nameof(EditTools))]
    public async Task TheRule_AnswersTheSame_ForAnAccountThatDoesNotExist_AnItemThatIsNoAccount_AndOneTheCallerMayNotChange(string toolName)
    {
        // Arrange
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
    [InlineData("ManageB2BAccounts,EditOwn_Account", true)]
    [InlineData("ManageB2BAccounts", false)]
    [InlineData("EditOwn_Account", false)]
    public async Task PickingTheTools_NeedsToManageB2BAccounts_AndToEditAccounts(string held, bool expected)
    {
        // Arrange
        using var services = CreateServices((permission, _) => held.Split(',').Contains(permission.Name));
        var policy = ActivatorUtilities.CreateInstance<EditB2BAccountPolicy>(services);

        // Act & Assert
        Assert.Equal(expected, await policy.CanOfferAsync(new ClaimsPrincipal(new ClaimsIdentity("test"))));
    }

    private static Dictionary<string, object> Arguments(string contentItemId = AccountId)
        => new() { ["contentItemId"] = contentItemId };

    private static void AssertChecked(IServiceProvider services, params (string Permission, object Resource)[] expected)
        => Assert.Equal(expected, services.GetRequiredService<FakeAuthorizationService>().Checks.ToArray());

    [Theory]
    [InlineData("ManageB2BAccounts,ViewContent", true)]
    [InlineData("ManageB2BAccounts", false)]
    [InlineData("ViewContent", false)]
    public async Task TheSummaryOfAnAccount_NeedsToManageB2BAccounts_AndToViewTheAccount(string held, bool expected)
    {
        // Arrange
        using var services = CreateServices((permission, _) => held.Split(',').Contains(permission.Name));

        // Act
        var decision = await AIToolAccessTestServices.DecideAsync(GetB2BAccountSummaryTool.TheName, services, new() { ["contentItemId"] = AccountId });

        // Assert
        Assert.Equal(expected, decision.IsAllowed);
    }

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

        // The account type can buy as a business.
        var part = new ContentPartDefinition(B2BAccountsConstants.ContentParts.B2BAccount, [], new JsonObject());
        var account = new ContentTypeDefinition("Account", "Account", [new ContentTypePartDefinition(B2BAccountsConstants.ContentParts.B2BAccount, part, new JsonObject())], new JsonObject());
        var definitions = new Mock<IContentDefinitionManager>();
        definitions.Setup(manager => manager.GetTypeDefinitionAsync("Account")).ReturnsAsync(account);
        services.AddSingleton(definitions.Object);

        return services.BuildServiceProvider();
    }
}
