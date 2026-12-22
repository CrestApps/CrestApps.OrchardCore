using System.Security.Claims;
using CrestApps.OrchardCore.AI.Access;
using CrestApps.OrchardCore.AI.Agent.Autoroute;
using CrestApps.OrchardCore.AI.Agent.ContentLocalization;
using CrestApps.OrchardCore.AI.Agent.Contents;
using CrestApps.OrchardCore.AI.Agent.Contents.Access;
using CrestApps.OrchardCore.AI.Agent.Flows;
using CrestApps.OrchardCore.AI.Agent.Menus;
using CrestApps.OrchardCore.AI.Agent.PublishLater;
using CrestApps.OrchardCore.AI.Agent.Taxonomies;
using CrestApps.OrchardCore.Tests.AI.Access;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using OrchardCore.ContentLocalization;
using OrchardCore.ContentLocalization.Models;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Metadata;
using OrchardCore.ContentManagement.Metadata.Models;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Tests.Agent.Contents;

/// <summary>
/// Who may call the tools that work on one content item: each asks for the permission the same admin action asks for, on
/// the version of the item the tool works on.
/// </summary>
public sealed class ContentToolAccessTests
{
    private const string ItemId = "item-1";

    private readonly ContentItem _published = new() { ContentItemId = ItemId, ContentItemVersionId = "v1", ContentType = "Article", Published = true };

    private readonly ContentItem _draft = new() { ContentItemId = ItemId, ContentItemVersionId = "v2", ContentType = "Article", Latest = true };

    private readonly Mock<IContentManager> _contentManager = new();

    /// <summary>
    /// The tool, the arguments after the ID as name=value, the permissions on the item in order, and the version checked.
    /// </summary>
    public static TheoryData<string, string, string, string> ItemTools => new()
    {
        { GetContentTool.TheName, null, "ViewContent", "v1" },
        { GetContentItemTool.TheName, null, "ViewContent", "v2" },
        { GetContentItemTool.TheName, "version=published", "ViewContent", "v1" },
        { PublishContentTool.TheName, null, "PublishContent", "v2" },
        { UnpublishContentTool.TheName, null, "PublishContent", "v2" },
        { ScheduleContentItemTool.TheName, null, "PublishContent", "v2" },
        { DeleteContentTool.TheName, null, "DeleteContent", "v2" },
        { DiscardContentItemDraftTool.TheName, null, "DeleteContent", "v2" },
        { CloneContentTool.TheName, null, "CloneContent", "v1" },
        { ChangeContentItemOwnerTool.TheName, null, "EditContent,EditContentOwner", "v2" },
        { SaveNestedContentItemTool.TheName, null, "EditContent", "v2" },
        { SaveNestedContentItemTool.TheName, "isDraft=false", "EditContent,PublishContent", "v2" },
        { RemoveNestedContentItemTool.TheName, null, "EditContent", "v2" },
        { RemoveNestedContentItemTool.TheName, "isDraft=false", "EditContent,PublishContent", "v2" },
        { LocalizeContentItemTool.TheName, null, "LocalizeContent", "v2" },
        { SetHomepageTool.TheName, null, "PublishContent", "v2" },
    };

    [Theory]
    [MemberData(nameof(ItemTools))]
    public async Task TheRule_AsksForThePermissionsOfTheAdminAction_OnTheVersionTheToolWorksOn(string toolName, string argument, string permissions, string versionId)
    {
        // Arrange
        using var services = CreateServices();

        // Act
        var decision = await AIToolAccessTestServices.DecideAsync(toolName, services, Arguments(argument));

        // Assert
        var checks = Checks(services)
            .Where(check => check.Resource is ContentItem item && item.ContentItemVersionId == versionId)
            .Select(check => check.Permission);

        Assert.True(decision.IsAllowed);
        Assert.Equal(permissions.Split(','), checks);
    }

    [Theory]
    [MemberData(nameof(ItemTools))]
    public async Task TheRule_RefusesACallerWithoutOneOfThePermissions(string toolName, string argument, string permissions, string versionId)
    {
        _ = versionId;

        foreach (var missing in permissions.Split(','))
        {
            // Arrange
            using var services = CreateServices(authorize: (permission, _) => permission.Name != missing);

            // Act
            var decision = await AIToolAccessTestServices.DecideAsync(toolName, services, Arguments(argument));

            // Assert
            Assert.False(decision.IsAllowed, $"The call ran without {missing}.");
        }
    }

    [Theory]
    [MemberData(nameof(ItemTools))]
    public async Task TheRule_RefusesAVisitor_WithoutLookingTheItemUp(string toolName, string argument, string permissions, string versionId)
    {
        // Arrange
        _ = (permissions, versionId);

        using var services = CreateServices(signedIn: false);

        // Act
        var decision = await AIToolAccessTestServices.DecideAsync(toolName, services, Arguments(argument));

        // Assert
        Assert.False(decision.IsAllowed);
        _contentManager.VerifyNoOtherCalls();
    }

    [Theory]
    [MemberData(nameof(ItemTools))]
    public async Task TheRule_AnswersTheSame_ForAnItemThatDoesNotExistAndOneTheCallerMayNotUse(string toolName, string argument, string permissions, string versionId)
    {
        // Arrange
        _ = (permissions, versionId);

        using var allowed = CreateServices();
        using var refused = CreateServices(authorize: (_, _) => false);
        var missingArguments = Arguments(argument);
        missingArguments["contentItemId"] = "nothing";

        // Act
        var missing = await AIToolAccessTestServices.DecideAsync(toolName, allowed, missingArguments);
        var notAllowed = await AIToolAccessTestServices.DecideAsync(toolName, refused, Arguments(argument));

        // Assert
        Assert.False(missing.IsAllowed);
        Assert.False(notAllowed.IsAllowed);
        Assert.Equal(notAllowed.Reason.Replace(ItemId, "nothing", StringComparison.Ordinal), missing.Reason);
    }

    [Fact]
    public async Task ChangingTheOwner_NeedsToPublishToo_WhenTheItemHasAPublishedVersion()
    {
        // Arrange
        using var services = CreateServices(authorize: (permission, _) => permission.Name != "PublishContent");

        // Act
        var decision = await AIToolAccessTestServices.DecideAsync(ChangeContentItemOwnerTool.TheName, services, Arguments(null));

        // Assert
        Assert.False(decision.IsAllowed);
        Assert.Contains(Checks(services), check => check.Permission == "PublishContent" && ReferenceEquals(check.Resource, _published));
    }

    [Fact]
    public async Task SettingTheHomepage_NeedsItsOwnPermissionToo()
    {
        // Arrange
        using var services = CreateServices(authorize: (permission, _) => permission.Name != "SetHomepage");

        // Act & Assert
        Assert.False((await AIToolAccessTestServices.DecideAsync(SetHomepageTool.TheName, services, Arguments(null))).IsAllowed);
    }

    [Theory]
    [InlineData("{\"ContentItemId\":\"item-1\"}", true, "EditContent", ItemId)]
    [InlineData("{\"ContentItemId\":\"item-1\"}", false, "EditContent,PublishContent", ItemId)]
    [InlineData("{\"ContentType\":\"Article\"}", true, "EditContent", null)]
    [InlineData("{\"contentType\":\"Article\"}", false, "EditContent,PublishContent", null)]
    public async Task SavingAnItem_ChecksTheLatestVersion_OrANewItemOwnedByTheCaller(string contentItem, bool isDraft, string permissions, string checkedItemId)
    {
        // Arrange
        using var services = CreateServices();

        // Act
        var decision = await AIToolAccessTestServices.DecideAsync(CreateOrUpdateContentTool.TheName, services, new() { ["contentItem"] = contentItem, ["isDraft"] = isDraft });

        // Assert
        Assert.True(decision.IsAllowed);
        Assert.Equal(permissions.Split(','), Checks(services).Select(check => check.Permission));
        Assert.All(Checks(services), check =>
        {
            var item = Assert.IsType<ContentItem>(check.Resource);

            Assert.Equal("Article", item.ContentType);
            Assert.Equal(checkedItemId, item.ContentItemId);
            Assert.Equal(checkedItemId is null ? AgentToolTestContext.UserId : null, item.Owner);
        });
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("[1]")]
    [InlineData("{\"ContentType\":\"Unknown\"}")]
    [InlineData("{}")]
    public async Task SavingAnItem_ThatNamesNothingToSave_IsRefused(string contentItem)
    {
        // Arrange
        using var services = CreateServices();

        // Act & Assert
        Assert.False((await AIToolAccessTestServices.DecideAsync(CreateOrUpdateContentTool.TheName, services, new() { ["contentItem"] = contentItem })).IsAllowed);
    }

    [Theory]
    [InlineData(ListContentItemVersionsTool.TheName, "ViewContent")]
    [InlineData(CompareContentItemVersionsTool.TheName, "EditContent")]
    public async Task ReadingTheVersions_ChecksTheCurrentVersion(string toolName, string permission)
    {
        // Arrange
        using var services = CreateServices();

        // Act
        var decision = await AIToolAccessTestServices.DecideAsync(toolName, services, Arguments(null));

        // Assert
        Assert.True(decision.IsAllowed);
        Assert.Equal((permission, (object)_draft), Assert.Single(Checks(services)));
    }

    [Fact]
    public async Task RestoringAVersion_ChecksThatVersion()
    {
        // Arrange
        using var services = CreateServices();

        // Act
        var decision = await AIToolAccessTestServices.DecideAsync(RestoreContentItemVersionTool.TheName, services, new() { ["contentItemVersionId"] = "v1" });

        // Assert
        Assert.True(decision.IsAllowed);
        Assert.Equal(("PublishContent", (object)_published), Assert.Single(Checks(services)));
    }

    [Theory]
    [InlineData(SaveMenuItemTool.TheName, "menuContentItemId", "ManageMenu")]
    [InlineData(DeleteMenuItemTool.TheName, "menuContentItemId", "ManageMenu")]
    [InlineData(SaveTaxonomyTermTool.TheName, "taxonomyContentItemId", "ManageTaxonomy")]
    [InlineData(DeleteTaxonomyTermTool.TheName, "taxonomyContentItemId", "ManageTaxonomy")]
    public async Task ChangingAMenuOrATaxonomy_NeedsToPublishIt_OnlyWhenTheChangeIsPublished(string toolName, string argument, string permission)
    {
        // Arrange
        using var draft = CreateServices(authorize: (asked, _) => asked.Name == permission);
        using var published = CreateServices(authorize: (asked, _) => asked.Name == permission);

        // Act
        var draftDecision = await AIToolAccessTestServices.DecideAsync(toolName, draft, new() { [argument] = ItemId });
        var publishDecision = await AIToolAccessTestServices.DecideAsync(toolName, published, new() { [argument] = ItemId, ["publish"] = true });

        // Assert
        Assert.True(draftDecision.IsAllowed);
        Assert.False(publishDecision.IsAllowed);
        Assert.Contains(Checks(published), check => check.Permission == "PublishContent" && ReferenceEquals(check.Resource, _draft));
    }

    [Theory]
    [InlineData(GetMenuTreeTool.TheName, "menu")]
    [InlineData(GetTaxonomyTermsTool.TheName, "taxonomy")]
    public async Task ListingEveryMenuOrTaxonomy_NeedsToViewAllContent_AndReadingOneOnlyThatOne(string toolName, string argument)
    {
        // Arrange: the caller may view what the site shows of this item and nothing else.
        using var services = CreateServices(authorize: (permission, resource) => permission.Name == "ViewContent" && ReferenceEquals(resource, _published));

        // Act
        var one = await AIToolAccessTestServices.DecideAsync(toolName, services, new() { [argument] = ItemId });
        var all = await AIToolAccessTestServices.DecideAsync(toolName, services);

        // Assert
        Assert.True(one.IsAllowed);
        Assert.False(all.IsAllowed);
    }

    [Theory]
    [InlineData(GetMenuTreeTool.TheName, "menu", null, "v1")]
    [InlineData(GetMenuTreeTool.TheName, "menu", "EditContent", "v2")]
    [InlineData(GetMenuTreeTool.TheName, "menu", "ManageMenu", "v2")]
    [InlineData(GetMenuTreeTool.TheName, "menu", "ManageTaxonomy", "v1")]
    [InlineData(GetTaxonomyTermsTool.TheName, "taxonomy", null, "v1")]
    [InlineData(GetTaxonomyTermsTool.TheName, "taxonomy", "EditContent", "v2")]
    [InlineData(GetTaxonomyTermsTool.TheName, "taxonomy", "ManageTaxonomy", "v2")]
    [InlineData(GetTaxonomyTermsTool.TheName, "taxonomy", "ManageMenu", "v1")]
    public async Task ReadingAMenuOrATaxonomy_GivesTheDraftOnlyToThoseWhoMayEditIt(string toolName, string argument, string held, string expectedVersionId)
    {
        // Arrange
        using var services = CreateServices(authorize: (permission, _) => permission.Name == "ViewContent" || permission.Name == held);

        // Act
        var decision = await AIToolAccessTestServices.DecideAsync(toolName, services, new() { [argument] = ItemId });

        // Assert
        var viewable = Assert.IsType<ViewableContentItems>(decision.Record);

        Assert.Equal(expectedVersionId, Assert.Single(viewable.Items).ContentItemVersionId);
    }

    [Theory]
    [InlineData(SearchForContentsTool.TheName, "EditContent")]
    [InlineData(GetContentItemLinkTool.TheName, "ViewContent")]
    public void ATool_ThatDoesNotDependOnOneItem_NeedsThePermissionForAllContent(string toolName, string permission)
    {
        // Act & Assert
        AIToolAccessTestServices.AssertNeeds(new Permission(permission), toolName);
    }

    [Theory]
    [InlineData("EditOwn_Article", true)]
    [InlineData("SomethingElse", false)]
    public async Task AUserWhoMayOnlyEditTheirOwnItemsOfOneType_MayPickTheTool(string held, bool expected)
    {
        // Arrange
        using var services = CreateServices(authorize: (permission, _) => permission.Name == held);
        var policy = ActivatorUtilities.CreateInstance<SaveContentItemPolicy>(services);

        // Act & Assert
        Assert.Equal(expected, await ((AIToolPermissionPolicy)policy).CanOfferAsync(new ClaimsPrincipal(new ClaimsIdentity("test"))));
    }

    [Fact]
    public async Task ReadingTheTranslations_NeedsToSeeEachOfThem()
    {
        // Arrange
        var french = new ContentItem { ContentItemId = "item-fr", ContentItemVersionId = "v-fr", ContentType = "Article", Latest = true };
        _draft.Alter<LocalizationPart>(part => part.LocalizationSet = "set-1");
        var localizations = new Mock<IContentLocalizationManager>();
        localizations.Setup(manager => manager.GetItemsForSetAsync("set-1")).ReturnsAsync([_draft, french]);
        using var services = CreateServices(authorize: (_, resource) => !ReferenceEquals(resource, french), configure: collection => collection.AddSingleton(localizations.Object));

        // Act
        var item = await AIToolAccessTestServices.DecideAsync(GetContentItemTool.TheName, services, Arguments(null));
        var withTranslations = await AIToolAccessTestServices.DecideAsync(GetContentItemTool.TheName, services, new() { ["contentItemId"] = ItemId, ["include"] = new[] { "localizations" } });

        // Assert
        Assert.True(item.IsAllowed);
        Assert.False(withTranslations.IsAllowed);
    }

    private static Dictionary<string, object> Arguments(string argument)
    {
        var arguments = new Dictionary<string, object> { ["contentItemId"] = ItemId };

        if (argument?.Split('=') is [var name, var value])
        {
            arguments[name] = bool.TryParse(value, out var flag) ? flag : value;
        }

        return arguments;
    }

    private static List<(string Permission, object Resource)> Checks(IServiceProvider services)
        => services.GetRequiredService<FakeAuthorizationService>().Checks;

    private ServiceProvider CreateServices(bool signedIn = true, Func<Permission, object, bool> authorize = null, Action<IServiceCollection> configure = null)
    {
        var article = new ContentTypeDefinition("Article", "Article");
        var definitions = new Mock<IContentDefinitionManager>();
        definitions.Setup(manager => manager.GetTypeDefinitionAsync("Article")).ReturnsAsync(article);
        definitions.Setup(manager => manager.ListTypeDefinitionsAsync()).ReturnsAsync([article]);

        _contentManager.Setup(manager => manager.GetAsync(ItemId, VersionOptions.Published)).ReturnsAsync(_published);
        _contentManager.Setup(manager => manager.GetAsync(ItemId, VersionOptions.Latest)).ReturnsAsync(_draft);
        _contentManager.Setup(manager => manager.GetAsync(ItemId, VersionOptions.Draft)).ReturnsAsync(_draft);
        _contentManager.Setup(manager => manager.GetVersionAsync("v1")).ReturnsAsync(_published);
        _contentManager.Setup(manager => manager.GetAllVersionsAsync(ItemId)).ReturnsAsync([_published, _draft]);
        _contentManager.Setup(manager => manager.NewAsync(It.IsAny<string>())).ReturnsAsync((string type) => new ContentItem { ContentType = type });

        var services = AgentToolTestContext.CreateServices(signedIn, authorize);

        services.AddSingleton(_contentManager.Object);
        services.AddSingleton(definitions.Object);
        configure?.Invoke(services);

        return services.BuildServiceProvider();
    }
}
