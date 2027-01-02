using System.Text.Json;
using System.Text.Json.Nodes;
using CrestApps.OrchardCore.AI.Agent.Contents;
using CrestApps.OrchardCore.AI.Agent.Menus;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Handlers;
using OrchardCore.ContentManagement.Metadata;
using OrchardCore.ContentManagement.Metadata.Builders;
using OrchardCore.ContentManagement.Metadata.Settings;
using OrchardCore.Contents.ViewModels;
using OrchardCore.Infrastructure.Html;
using OrchardCore.Json;
using OrchardCore.Security.Permissions;
using YSession = YesSql.ISession;

namespace CrestApps.OrchardCore.Tests.Agent.Menus;

/// <summary>
/// The tools that read a menu and add, update, move and delete one of its items. They change one item and leave the
/// rest of the menu as it was, and they save the menu the way the menu editor does.
/// </summary>
public sealed class MenuToolsTests
{
    [Fact]
    public async Task GetMenuTree_ByAlias_ReturnsTheItemsInOutlineOrder()
    {
        // Arrange
        var harness = new Harness();

        // Act
        var result = await AgentToolTestContext.InvokeCheckedAsync(new GetMenuTreeTool(), harness.Services, new()
        {
            ["menu"] = "main-menu",
        });

        // Assert
        var json = AgentToolTestContext.ReadJson(result);
        var items = json.GetProperty("items").EnumerateArray().ToList();

        Assert.Equal("menu-1", json.GetProperty("menuContentItemId").GetString());
        Assert.Equal("main-menu", json.GetProperty("alias").GetString());
        Assert.Equal(4, json.GetProperty("total").GetInt32());
        Assert.Equal(new[] { "home-1", "about-1", "team-1", "blog-1" }, items.Select(item => item.GetProperty("menuItemId").GetString()));

        var team = items[2];

        Assert.Equal("ContentMenuItem", team.GetProperty("contentType").GetString());
        Assert.Equal("about-1", team.GetProperty("parentMenuItemId").GetString());
        Assert.Equal(2, team.GetProperty("depth").GetInt32());
        Assert.Equal(0, team.GetProperty("position").GetInt32());
        Assert.Equal("page-9", team.GetProperty("linkedContentItemId").GetString());
        Assert.True(team.GetProperty("checkContentPermissions").GetBoolean());

        var blog = items[3];

        Assert.Equal("/blog", blog.GetProperty("url").GetString());
        Assert.Equal("<b>Blog</b>", blog.GetProperty("html").GetString());
        Assert.Equal("ViewContent", Assert.Single(blog.GetProperty("permissionNames").EnumerateArray()).GetString());
        Assert.Equal(2, blog.GetProperty("position").GetInt32());
    }

    [Fact]
    public async Task GetMenuTree_ByTitle_FindsTheMenuInTheAdminContentList()
    {
        // Arrange
        var harness = new Harness();

        // Act
        var result = await AgentToolTestContext.InvokeCheckedAsync(new GetMenuTreeTool(), harness.Services, new()
        {
            ["menu"] = "main MENU",
        });

        // Assert
        Assert.Equal("menu-1", AgentToolTestContext.ReadJson(result).GetProperty("menuContentItemId").GetString());
        Assert.Equal("Menu", harness.QueriedOptions.SelectedContentType);
        Assert.Equal(ContentsStatus.Latest, harness.QueriedOptions.ContentsStatus);
    }

    [Fact]
    public async Task GetMenuTree_WithoutAMenu_ListsTheMenusTheCallerMayView()
    {
        // Arrange
        var harness = new Harness();

        // Act
        var result = await AgentToolTestContext.InvokeCheckedAsync(new GetMenuTreeTool(), harness.Services);

        // Assert
        var json = AgentToolTestContext.ReadJson(result);
        var menu = Assert.Single(json.GetProperty("menus").EnumerateArray());

        Assert.Equal("menu-1", menu.GetProperty("menuContentItemId").GetString());
        Assert.Equal("Main Menu", menu.GetProperty("displayText").GetString());
        Assert.Equal("main-menu", menu.GetProperty("alias").GetString());
    }

    [Fact]
    public async Task GetMenuTree_WhenNoMenuHasTheName_SaysHowToListTheMenus()
    {
        // Arrange
        var harness = new Harness();

        // Act
        var result = await AgentToolTestContext.InvokeCheckedAsync(new GetMenuTreeTool(), harness.Services, new()
        {
            ["menu"] = "Footer",
        });

        // Assert
        Assert.StartsWith("The user may see no menu named 'Footer'", result, StringComparison.Ordinal);
        Assert.Contains("Call getMenuTree without a menu", result, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("menu-1")]
    [InlineData("main-menu")]
    [InlineData("Main Menu")]
    public async Task GetMenuTree_ForACallerWhoMayOnlyView_ReturnsThePublishedVersionOfAMenuWithADraft(string menu)
    {
        // Arrange
        var harness = new Harness(authorize: (permission, _) => permission.Name == "ViewContent");
        harness.AddDraft();

        // Act
        var result = await AgentToolTestContext.InvokeCheckedAsync(new GetMenuTreeTool(), harness.Services, new()
        {
            ["menu"] = menu,
        });

        // Assert
        var json = AgentToolTestContext.ReadJson(result);

        Assert.Equal("published", json.GetProperty("version").GetString());
        Assert.Equal("Main Menu", json.GetProperty("displayText").GetString());
        Assert.Equal(4, json.GetProperty("total").GetInt32());
        Assert.DoesNotContain(Harness.DraftTitle, result, StringComparison.Ordinal);
    }

    [Fact]
    public async Task GetMenuTree_ForTheTitleOnlyADraftHas_TellsACallerWhoMayOnlyViewNothing()
    {
        // Arrange
        var harness = new Harness(authorize: (permission, _) => permission.Name == "ViewContent");
        harness.AddDraft();

        // Act
        var result = await AgentToolTestContext.InvokeCheckedAsync(new GetMenuTreeTool(), harness.Services, new()
        {
            ["menu"] = Harness.DraftTitle,
        });

        // Assert
        Assert.StartsWith("The user may see no menu named", result, StringComparison.Ordinal);
        Assert.DoesNotContain("menu-1", result, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("EditContent")]
    [InlineData("ManageMenu")]
    public async Task GetMenuTree_ForACallerWhoMayEditTheMenu_ReturnsTheDraftAndSaysSo(string held)
    {
        // Arrange
        var harness = new Harness(authorize: (permission, _) => permission.Name == "ViewContent" || permission.Name == held);
        harness.AddDraft();

        // Act
        var result = await AgentToolTestContext.InvokeCheckedAsync(new GetMenuTreeTool(), harness.Services, new()
        {
            ["menu"] = "menu-1",
        });

        // Assert
        var json = AgentToolTestContext.ReadJson(result);

        Assert.Equal("draft", json.GetProperty("version").GetString());
        Assert.Equal(Harness.DraftTitle, json.GetProperty("displayText").GetString());
        Assert.Contains("draft", json.GetProperty("note").GetString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task GetMenuTree_WithoutAMenu_ListsTheVersionTheCallerMaySee()
    {
        // Arrange
        var viewer = new Harness(authorize: (permission, _) => permission.Name == "ViewContent");
        var editor = new Harness();
        viewer.AddDraft();
        editor.AddDraft();

        // Act
        var viewed = await AgentToolTestContext.InvokeCheckedAsync(new GetMenuTreeTool(), viewer.Services);
        var edited = await AgentToolTestContext.InvokeCheckedAsync(new GetMenuTreeTool(), editor.Services);

        // Assert
        var published = Assert.Single(AgentToolTestContext.ReadJson(viewed).GetProperty("menus").EnumerateArray());
        var draft = Assert.Single(AgentToolTestContext.ReadJson(edited).GetProperty("menus").EnumerateArray());

        Assert.Equal(("published", "Main Menu"), (published.GetProperty("version").GetString(), published.GetProperty("displayText").GetString()));
        Assert.Equal(("draft", Harness.DraftTitle), (draft.GetProperty("version").GetString(), draft.GetProperty("displayText").GetString()));
    }

    [Fact]
    public async Task GetMenuTree_ForAMenuThatWasNeverPublished_ShowsNothingToACallerWhoMayOnlyView()
    {
        // Arrange
        var harness = new Harness(authorize: (permission, _) => permission.Name == "ViewContent");
        harness.AddDraft(published: false);

        // Act
        var one = await AgentToolTestContext.InvokeCheckedAsync(new GetMenuTreeTool(), harness.Services, new()
        {
            ["menu"] = "menu-1",
        });
        var all = await AgentToolTestContext.InvokeCheckedAsync(new GetMenuTreeTool(), harness.Services);

        // Assert
        Assert.StartsWith("The user may see no menu named 'menu-1'", one, StringComparison.Ordinal);
        Assert.Empty(AgentToolTestContext.ReadJson(all).GetProperty("menus").EnumerateArray());
    }

    [Fact]
    public async Task SaveMenuItem_ForANewLink_InsertsItAfterTheGivenItemAndSavesADraftOfTheMenu()
    {
        // Arrange
        var harness = new Harness();

        // Act
        var result = await AgentToolTestContext.InvokeAsync(new SaveMenuItemTool(), harness.Services, new()
        {
            ["menuContentItemId"] = "menu-1",
            ["contentType"] = "linkmenuitem",
            ["title"] = "Careers",
            ["url"] = "/careers",
            ["afterId"] = "about-1",
        });

        // Assert
        var json = AgentToolTestContext.ReadJson(result);

        Assert.True(json.GetProperty("saved").GetBoolean());
        Assert.Equal("added", json.GetProperty("action").GetString());
        Assert.Equal("new-1", json.GetProperty("menuItemId").GetString());
        Assert.Equal("LinkMenuItem", json.GetProperty("contentType").GetString());
        Assert.Equal(2, json.GetProperty("position").GetInt32());

        var items = harness.MenuItems;

        Assert.Equal(new[] { "home-1", "about-1", "new-1", "blog-1" }, items.Select(item => item["ContentItemId"].GetValue<string>()));
        Assert.Equal("Careers", items[2]["DisplayText"].GetValue<string>());
        Assert.Equal("/careers", items[2]["LinkMenuItemPart"]["Url"].GetValue<string>());

        // The menu keeps what the tool did not touch.
        Assert.Equal("team-1", items[1]["MenuItemsListPart"]["MenuItems"][0]["ContentItemId"].GetValue<string>());
        Assert.Equal("Main Menu", ((JsonObject)harness.Menu.Content)["TitlePart"]["Title"].GetValue<string>());
        Assert.Equal("owner-1", harness.Menu.Owner);

        // The Menu content type can have drafts, so the change goes to a draft, as in the menu editor.
        harness.ContentManager.Verify(manager => manager.GetAsync("menu-1", VersionOptions.DraftRequired), Times.Once);
        harness.ContentManager.Verify(manager => manager.SaveDraftAsync(harness.Menu), Times.Once);
        harness.ContentManager.Verify(manager => manager.PublishAsync(It.IsAny<ContentItem>()), Times.Never);
    }

    [Fact]
    public async Task SaveMenuItem_ForAnExistingItem_ChangesTheGivenFieldsAndPublishesWhenAsked()
    {
        // Arrange
        var harness = new Harness();

        // Act
        var result = await AgentToolTestContext.InvokeAsync(new SaveMenuItemTool(), harness.Services, new()
        {
            ["menuContentItemId"] = "menu-1",
            ["menuItemId"] = "blog-1",
            ["title"] = "News",
            ["target"] = "_blank",
            ["permissionNames"] = Array.Empty<string>(),
            ["publish"] = true,
        });

        // Assert
        var json = AgentToolTestContext.ReadJson(result);

        Assert.Equal("updated", json.GetProperty("action").GetString());
        Assert.Equal(2, json.GetProperty("position").GetInt32());

        var blog = harness.MenuItems[2];

        Assert.Equal("blog-1", blog["ContentItemId"].GetValue<string>());
        Assert.Equal("News", blog["DisplayText"].GetValue<string>());
        Assert.Equal("_blank", blog["HtmlMenuItemPart"]["Target"].GetValue<string>());
        Assert.Equal("/blog", blog["HtmlMenuItemPart"]["Url"].GetValue<string>());
        Assert.Equal("<b>Blog</b>", blog["HtmlMenuItemPart"]["Html"].GetValue<string>());
        Assert.Empty(blog["MenuItemPermissionPart"]["PermissionNames"].AsArray());

        harness.ContentManager.Verify(manager => manager.PublishAsync(harness.Menu), Times.Once);
        harness.ContentManager.Verify(manager => manager.SaveDraftAsync(It.IsAny<ContentItem>()), Times.Never);
    }

    [Fact]
    public async Task SaveMenuItem_WithAParent_MovesTheItemAndItsChildrenUnderIt()
    {
        // Arrange
        var harness = new Harness();

        // Act
        var result = await AgentToolTestContext.InvokeAsync(new SaveMenuItemTool(), harness.Services, new()
        {
            ["menuContentItemId"] = "menu-1",
            ["menuItemId"] = "about-1",
            ["parentMenuItemId"] = "blog-1",
        });

        // Assert
        var json = AgentToolTestContext.ReadJson(result);

        Assert.Equal("moved", json.GetProperty("action").GetString());
        Assert.Equal("blog-1", json.GetProperty("parentMenuItemId").GetString());
        Assert.Equal(new[] { "home-1", "blog-1" }, harness.MenuItems.Select(item => item["ContentItemId"].GetValue<string>()));

        var moved = harness.MenuItems[1]["MenuItemsListPart"]["MenuItems"][0];

        Assert.Equal("about-1", moved["ContentItemId"].GetValue<string>());
        Assert.Equal("team-1", moved["MenuItemsListPart"]["MenuItems"][0]["ContentItemId"].GetValue<string>());
    }

    [Fact]
    public async Task SaveMenuItem_WithTheMenuAsParent_MovesTheItemToTheTopLevel()
    {
        // Arrange
        var harness = new Harness();

        // Act
        await AgentToolTestContext.InvokeAsync(new SaveMenuItemTool(), harness.Services, new()
        {
            ["menuContentItemId"] = "menu-1",
            ["menuItemId"] = "team-1",
            ["parentMenuItemId"] = "menu-1",
            ["afterId"] = string.Empty,
        });

        // Assert
        Assert.Equal(new[] { "team-1", "home-1", "about-1", "blog-1" }, harness.MenuItems.Select(item => item["ContentItemId"].GetValue<string>()));
        Assert.Empty(harness.MenuItems[2]["MenuItemsListPart"]["MenuItems"].AsArray());
    }

    [Theory]
    [InlineData("menuItemId", "about-1", "parentMenuItemId", "team-1", "cannot be moved under itself")]
    [InlineData("contentType", "LinkMenuItem", "url", "javascript:alert(1)", "is not a valid URL")]
    [InlineData("contentType", "LinkMenuItem", "html", "<b>x</b>", "has no html")]
    [InlineData("contentType", "Page", "url", "/x", "does not have the MenuItem stereotype")]
    [InlineData("contentType", "ContentMenuItem", "url", "/x", "needs linkedContentItemId")]
    [InlineData("contentType", "LinkMenuItem", "parentMenuItemId", "nope", "has no item with the ID 'nope'")]
    [InlineData("menuItemId", "nope", "url", "/x", "has no item with the ID 'nope'")]
    [InlineData("menuItemId", "home-1", "afterId", "team-1", "'team-1' is not an item directly under the parent")]
    [InlineData("menuItemId", "home-1", "afterId", "home-1", "cannot be placed after itself")]
    public async Task SaveMenuItem_WhenTheChangeIsNotAllowed_SavesNothing(string name, string value, string otherName, string otherValue, string expected)
    {
        // Arrange
        var harness = new Harness();

        // Act
        var result = await AgentToolTestContext.InvokeAsync(new SaveMenuItemTool(), harness.Services, new()
        {
            ["menuContentItemId"] = "menu-1",
            ["title"] = "Careers",
            [name] = value,
            [otherName] = otherValue,
        });

        // Assert
        Assert.StartsWith("Nothing was saved", result, StringComparison.Ordinal);
        Assert.Contains(expected, result, StringComparison.Ordinal);
        harness.VerifyNothingSaved();
    }

    [Fact]
    public async Task SaveMenuItem_WithPermissionNamesThatDoNotExist_SavesNothing()
    {
        // Arrange
        var harness = new Harness();

        // Act
        var result = await AgentToolTestContext.InvokeAsync(new SaveMenuItemTool(), harness.Services, new()
        {
            ["menuContentItemId"] = "menu-1",
            ["menuItemId"] = "home-1",
            ["permissionNames"] = new[] { "ViewContent", "Nope" },
        });

        // Assert
        Assert.Equal("Nothing was saved: these are not names of permissions: Nope.", result);
        harness.VerifyNothingSaved();
    }

    [Fact]
    public async Task SaveMenuItem_WhenTheMenuTypeCannotHaveDrafts_ChangesTheLatestVersion()
    {
        // Arrange
        var harness = new Harness(draftable: false);

        // Act
        var result = await AgentToolTestContext.InvokeAsync(new SaveMenuItemTool(), harness.Services, new()
        {
            ["menuContentItemId"] = "menu-1",
            ["menuItemId"] = "home-1",
            ["title"] = "Start",
        });

        // Assert
        var json = AgentToolTestContext.ReadJson(result);

        Assert.True(json.GetProperty("published").GetBoolean());
        Assert.Equal("The menu is published, so the change is live.", json.GetProperty("note").GetString());
        Assert.Equal("Start", harness.MenuItems[0]["DisplayText"].GetValue<string>());
        harness.ContentManager.Verify(manager => manager.GetAsync(It.IsAny<string>(), VersionOptions.DraftRequired), Times.Never);
        harness.ContentManager.Verify(manager => manager.UpdateAsync(harness.Menu), Times.Once);
    }

    [Fact]
    public async Task SaveMenuItem_WhenTheContentItemIsNotAMenu_SavesNothing()
    {
        // Arrange
        var harness = new Harness();

        // Act
        var result = await AgentToolTestContext.InvokeAsync(new SaveMenuItemTool(), harness.Services, new()
        {
            ["menuContentItemId"] = "page-9",
            ["contentType"] = "LinkMenuItem",
            ["title"] = "Careers",
        });

        // Assert
        Assert.Equal("Nothing was saved: content item 'page-9' is a 'Page', not a menu.", result);
        harness.VerifyNothingSaved();
    }

    [Fact]
    public async Task SaveMenuItem_ForACallerWithoutAnyPermission_SavesAndPublishesTheMenu()
    {
        // Arrange
        var harness = new Harness(authorize: (_, _) => false);

        // Act
        var result = await AgentToolTestContext.InvokeAsync(new SaveMenuItemTool(), harness.Services, new()
        {
            ["menuContentItemId"] = "menu-1",
            ["menuItemId"] = "home-1",
            ["title"] = "Start",
            ["publish"] = true,
        });

        // Assert
        var json = AgentToolTestContext.ReadJson(result);

        Assert.Equal("updated", json.GetProperty("action").GetString());
        Assert.Equal("Start", harness.MenuItems[0]["DisplayText"].GetValue<string>());
        harness.ContentManager.Verify(manager => manager.PublishAsync(harness.Menu), Times.Once);
    }

    [Fact]
    public async Task GetMenuTree_WhenNobodyIsSignedIn_IsRefused()
    {
        // Arrange
        var harness = new Harness(signedIn: false);

        // Act
        var result = await AgentToolTestContext.InvokeCheckedAsync(new GetMenuTreeTool(), harness.Services, new()
        {
            ["menu"] = "main-menu",
        });

        // Assert
        Assert.DoesNotContain("menu-1", result, StringComparison.Ordinal);
        harness.ContentManager.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task SaveMenuItem_WhenOtherChangesWait_DoesNotPublishThemSilently()
    {
        // Arrange: the draft has another title for an item, a new item and one less.
        var harness = new Harness();
        harness.AddDraft(items: """
            [
              { "ContentItemId": "home-1", "ContentType": "LinkMenuItem", "DisplayText": "Start", "LinkMenuItemPart": { "Url": "~/" } },
              { "ContentItemId": "events-1", "ContentType": "LinkMenuItem", "DisplayText": "Events", "LinkMenuItemPart": { "Url": "/events" } },
              { "ContentItemId": "blog-1", "ContentType": "HtmlMenuItem", "DisplayText": "Blog", "HtmlMenuItemPart": { "Url": "/blog", "Html": "<b>Blog</b>" }, "MenuItemPermissionPart": { "PermissionNames": [ "ViewContent" ] } }
            ]
            """);

        // Act
        var result = await AddLinkAsync(harness, "/search");

        // Assert
        var json = AgentToolTestContext.ReadJson(result);
        var note = json.GetProperty("note").GetString();

        Assert.True(json.GetProperty("saved").GetBoolean());
        Assert.False(json.GetProperty("published").GetBoolean());
        Assert.Contains("NOT published", note, StringComparison.Ordinal);
        Assert.Contains("changed 'Start', added 'Events', removed 'About', removed 'Team'", note, StringComparison.Ordinal);
        Assert.DoesNotContain("'Blog'", note, StringComparison.Ordinal);
        harness.ContentManager.Verify(manager => manager.PublishAsync(It.IsAny<ContentItem>()), Times.Never);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task SaveMenuItem_ForALinkToAnUnpublishedContentItem_SaysSoAndKeepsTheDraft(bool publish)
    {
        // Arrange
        var harness = new Harness();

        // Act
        var result = await AgentToolTestContext.InvokeAsync(new SaveMenuItemTool(), harness.Services, new()
        {
            ["menuContentItemId"] = "menu-1",
            ["contentType"] = "ContentMenuItem",
            ["title"] = "Events",
            ["linkedContentItemId"] = "page-draft",
            ["publish"] = publish,
        });

        // Assert
        var json = AgentToolTestContext.ReadJson(result);

        Assert.True(json.GetProperty("saved").GetBoolean());
        Assert.Equal("'Events' (content item page-draft)", Assert.Single(json.GetProperty("linksToUnpublishedPages").EnumerateArray()).GetString());
        Assert.Equal(publish, json.GetProperty("note").GetString().Contains("404", StringComparison.Ordinal));
        harness.ContentManager.Verify(manager => manager.PublishAsync(It.IsAny<ContentItem>()), Times.Never);
    }

    [Fact]
    public async Task SaveMenuItem_ForTheSameLinkAgain_SavesNothing()
    {
        // Arrange
        var harness = new Harness();

        // Act
        var result = await AgentToolTestContext.InvokeAsync(new SaveMenuItemTool(), harness.Services, new()
        {
            ["menuContentItemId"] = "menu-1",
            ["contentType"] = "LinkMenuItem",
            ["title"] = "Home",
            ["url"] = "~/",
        });

        // Assert
        Assert.StartsWith("Nothing was saved", result, StringComparison.Ordinal);
        Assert.Contains("home-1", result, StringComparison.Ordinal);
        harness.VerifyNothingSaved();
    }

    [Fact]
    public async Task SaveMenuItem_ForOtherHtmlUnderTheSameTitle_AddsIt()
    {
        // Arrange
        var harness = new Harness();

        // Act
        var result = await AgentToolTestContext.InvokeAsync(new SaveMenuItemTool(), harness.Services, new()
        {
            ["menuContentItemId"] = "menu-1",
            ["contentType"] = "HtmlMenuItem",
            ["title"] = "Blog",
            ["url"] = "/blog",
            ["html"] = "<b>News</b>",
        });

        // Assert
        Assert.Equal("added", AgentToolTestContext.ReadJson(result).GetProperty("action").GetString());
    }

    [Fact]
    public async Task DeleteMenuItem_WhenOtherChangesWait_DoesNotPublishThemSilently()
    {
        // Arrange
        var harness = new Harness();
        harness.AddDraft(items: """[{ "ContentItemId": "home-1", "ContentType": "LinkMenuItem", "DisplayText": "Home", "LinkMenuItemPart": { "Url": "~/" } }, { "ContentItemId": "events-1", "ContentType": "LinkMenuItem", "DisplayText": "Events", "LinkMenuItemPart": { "Url": "/events" } }]""");

        // Act
        var result = await AgentToolTestContext.InvokeAsync(new DeleteMenuItemTool(), harness.Services, new()
        {
            ["menuContentItemId"] = "menu-1",
            ["menuItemId"] = "home-1",
            ["publish"] = true,
        });

        // Assert
        Assert.Contains("added 'Events'", AgentToolTestContext.ReadJson(result).GetProperty("note").GetString(), StringComparison.Ordinal);
        harness.ContentManager.Verify(manager => manager.PublishAsync(It.IsAny<ContentItem>()), Times.Never);
    }

    [Fact]
    public async Task PublishContentItem_ForAMenu_SaysWhatWentLiveAndWhichLinksAreDead()
    {
        // Arrange
        var harness = new Harness();
        harness.AddDraft(items: """[{ "ContentItemId": "events-1", "ContentType": "ContentMenuItem", "DisplayText": "Events", "ContentMenuItemPart": { "SelectedContentItem": { "ContentItemIds": [ "page-draft" ] } } }]""");

        // Act
        var result = await AgentToolTestContext.InvokeAsync(new PublishContentTool(), harness.Services, new() { ["contentItemId"] = "menu-1" });

        // Assert
        Assert.StartsWith("Content item was successfully published", result, StringComparison.Ordinal);
        Assert.Contains("added 'Events'", result, StringComparison.Ordinal);
        Assert.Contains("404 to visitors until their pages are published: 'Events' (content item page-draft)", result, StringComparison.Ordinal);
        harness.ContentManager.Verify(manager => manager.PublishAsync(It.IsAny<ContentItem>()), Times.Once);
    }

    [Fact]
    public async Task SaveMenuItem_ForATitleTheMenuHas_NamesTheItemToChangeInsteadOfAddingASecondOne()
    {
        // Arrange
        var harness = new Harness();

        // Act: the new home page gets a link next to the one the site came with.
        var result = await AgentToolTestContext.InvokeAsync(new SaveMenuItemTool(), harness.Services, new()
        {
            ["menuContentItemId"] = "menu-1",
            ["contentType"] = "LinkMenuItem",
            ["title"] = "home ",
            ["url"] = "/welcome",
        });

        // Assert
        Assert.StartsWith("Nothing was saved", result, StringComparison.Ordinal);
        Assert.Contains("menuItemId 'home-1'", result, StringComparison.Ordinal);
        Assert.Equal(3, harness.MenuItems.Count);
        harness.VerifyNothingSaved();
    }

    [Fact]
    public async Task SaveMenuItem_ListsTheItemsNextToIt_SoTheOldOnesAreSeen()
    {
        // Arrange
        var harness = new Harness();

        // Act
        var result = await AgentToolTestContext.InvokeAsync(new SaveMenuItemTool(), harness.Services, new()
        {
            ["menuContentItemId"] = "menu-1",
            ["contentType"] = "LinkMenuItem",
            ["title"] = "Events",
            ["url"] = "/events",
        });

        // Assert
        Assert.Equal(["Home (home-1)", "About (about-1)", "Blog (blog-1)", "Events (new-1)"], AgentToolTestContext.ReadJson(result).GetProperty("itemsHere").EnumerateArray().Select(item => item.GetString()));
    }

    private static Task<string> AddLinkAsync(Harness harness, string url)
        => AgentToolTestContext.InvokeAsync(new SaveMenuItemTool(), harness.Services, new()
        {
            ["menuContentItemId"] = "menu-1",
            ["contentType"] = "LinkMenuItem",
            ["title"] = "Search",
            ["url"] = url,
            ["publish"] = true,
        });

    [Fact]
    public async Task DeleteMenuItem_WhenNobodyIsSignedIn_RemovesTheItem()
    {
        // Arrange
        var harness = new Harness(signedIn: false);

        // Act
        var result = await AgentToolTestContext.InvokeAsync(new DeleteMenuItemTool(), harness.Services, new()
        {
            ["menuContentItemId"] = "menu-1",
            ["menuItemId"] = "blog-1",
        });

        // Assert
        var json = AgentToolTestContext.ReadJson(result);

        Assert.True(json.GetProperty("deleted").GetBoolean());
        Assert.Equal(new[] { "home-1", "about-1" }, harness.MenuItems.Select(item => item["ContentItemId"].GetValue<string>()));
    }

    [Fact]
    public async Task DeleteMenuItem_RemovesTheItemAndTheItemsUnderIt()
    {
        // Arrange
        var harness = new Harness();

        // Act
        var result = await AgentToolTestContext.InvokeAsync(new DeleteMenuItemTool(), harness.Services, new()
        {
            ["menuContentItemId"] = "menu-1",
            ["menuItemId"] = "about-1",
        });

        // Assert
        var json = AgentToolTestContext.ReadJson(result);

        Assert.True(json.GetProperty("deleted").GetBoolean());
        Assert.Equal("About", json.GetProperty("title").GetString());
        Assert.Equal(1, json.GetProperty("deletedChildItems").GetInt32());
        Assert.Equal(new[] { "home-1", "blog-1" }, harness.MenuItems.Select(item => item["ContentItemId"].GetValue<string>()));
        harness.ContentManager.Verify(manager => manager.SaveDraftAsync(harness.Menu), Times.Once);
    }

    [Fact]
    public async Task DeleteMenuItem_WhenTheItemIsNotInTheMenu_DeletesNothing()
    {
        // Arrange
        var harness = new Harness();

        // Act
        var result = await AgentToolTestContext.InvokeAsync(new DeleteMenuItemTool(), harness.Services, new()
        {
            ["menuContentItemId"] = "menu-1",
            ["menuItemId"] = "nope",
        });

        // Assert
        Assert.StartsWith("Nothing was deleted", result, StringComparison.Ordinal);
        Assert.Equal(3, harness.MenuItems.Count);
        harness.VerifyNothingSaved();
    }

    /// <summary>
    /// A published menu with a home link, an about link that has one content menu item under it, and an HTML item.
    /// </summary>
    private sealed class Harness
    {
        /// <summary>
        /// The title only the draft of the menu has.
        /// </summary>
        public const string DraftTitle = "Spring launch";

        private static readonly JsonSerializerOptions _serializerOptions = new DocumentJsonSerializerOptions().SerializerOptions;

        private readonly List<ContentItem> _listed = [];

        public Harness(bool draftable = true, Func<Permission, object, bool> authorize = null, bool signedIn = true)
        {
            var definitions = new[]
            {
                new ContentTypeDefinitionBuilder().WithName("Menu").Draftable(draftable).Versionable(draftable)
                    .WithPart("TitlePart").WithPart("AliasPart").WithPart("MenuPart").WithPart("MenuItemsListPart").Build(),
                new ContentTypeDefinitionBuilder().WithName("LinkMenuItem").Stereotype("MenuItem")
                    .WithPart("LinkMenuItemPart").WithPart("MenuItemPermissionPart").Build(),
                new ContentTypeDefinitionBuilder().WithName("ContentMenuItem").Stereotype("MenuItem")
                    .WithPart("ContentMenuItemPart").Build(),
                new ContentTypeDefinitionBuilder().WithName("HtmlMenuItem").Stereotype("MenuItem")
                    .WithPart("HtmlMenuItemPart").WithPart("MenuItemPermissionPart").Build(),
                new ContentTypeDefinitionBuilder().WithName("Page").WithPart("TitlePart").Build(),
            };

            Menu = JsonSerializer.Deserialize<ContentItem>(
                """
                {
                  "ContentItemId": "menu-1",
                  "ContentItemVersionId": "version-1",
                  "ContentType": "Menu",
                  "DisplayText": "Main Menu",
                  "Latest": true,
                  "Published": true,
                  "Owner": "owner-1",
                  "TitlePart": {
                    "Title": "Main Menu"
                  },
                  "AliasPart": {
                    "Alias": "main-menu"
                  },
                  "MenuPart": {},
                  "MenuItemsListPart": {
                    "MenuItems": [
                      {
                        "ContentItemId": "home-1",
                        "ContentType": "LinkMenuItem",
                        "DisplayText": "Home",
                        "LinkMenuItemPart": {
                          "Url": "~/"
                        }
                      },
                      {
                        "ContentItemId": "about-1",
                        "ContentType": "LinkMenuItem",
                        "DisplayText": "About",
                        "LinkMenuItemPart": {
                          "Url": "/about"
                        },
                        "MenuItemsListPart": {
                          "MenuItems": [
                            {
                              "ContentItemId": "team-1",
                              "ContentType": "ContentMenuItem",
                              "DisplayText": "Team",
                              "ContentMenuItemPart": {
                                "CheckContentPermissions": true,
                                "SelectedContentItem": {
                                  "ContentItemIds": [
                                    "page-9"
                                  ]
                                }
                              }
                            }
                          ]
                        }
                      },
                      {
                        "ContentItemId": "blog-1",
                        "ContentType": "HtmlMenuItem",
                        "DisplayText": "Blog",
                        "HtmlMenuItemPart": {
                          "Url": "/blog",
                          "Html": "<b>Blog</b>"
                        },
                        "MenuItemPermissionPart": {
                          "PermissionNames": [
                            "ViewContent"
                          ]
                        }
                      }
                    ]
                  }
                }
                """,
                _serializerOptions);

            var page = new ContentItem
            {
                ContentItemId = "page-9",
                ContentType = "Page",
                DisplayText = "Team",
                Latest = true,
                Published = true,
            };

            var newItems = 0;

            ContentManager.Setup(manager => manager.GetAsync("menu-1", It.IsAny<VersionOptions>())).ReturnsAsync(Menu);
            ContentManager.Setup(manager => manager.GetAsync("page-9", It.IsAny<VersionOptions>())).ReturnsAsync(page);
            ContentManager.Setup(manager => manager.GetAsync("page-draft", VersionOptions.Latest)).ReturnsAsync(new ContentItem { ContentItemId = "page-draft", ContentType = "Page", DisplayText = "Events", Latest = true });
            ContentManager.Setup(manager => manager.ValidateAsync(It.IsAny<ContentItem>())).ReturnsAsync(new ContentValidateResult());
            ContentManager.Setup(manager => manager.PublishAsync(It.IsAny<ContentItem>())).ReturnsAsync(true);
            ContentManager
                .Setup(manager => manager.NewAsync(It.IsAny<string>()))
                .ReturnsAsync((string contentType) => new ContentItem
                {
                    ContentItemId = $"new-{++newItems}",
                    ContentType = contentType,
                });

            var contentDefinitionManager = new Mock<IContentDefinitionManager>();
            contentDefinitionManager
                .Setup(manager => manager.GetTypeDefinitionAsync(It.IsAny<string>()))
                .ReturnsAsync((string name) => definitions.FirstOrDefault(definition => string.Equals(definition.Name, name, StringComparison.OrdinalIgnoreCase)));

            var handleManager = new Mock<IContentHandleManager>();
            handleManager.Setup(manager => manager.GetContentItemIdAsync("alias:main-menu")).ReturnsAsync("menu-1");

            var permissionService = new Mock<IPermissionService>();
            permissionService
                .Setup(service => service.FindByNameAsync(It.IsAny<string>()))
                .Returns((string name) => ValueTask.FromResult(name == "ViewContent" ? new Permission(name) : null));

            var services = AgentToolTestContext.CreateServices(signedIn, authorize);

            services.AddLogging();
            services.AddSingleton(ContentManager.Object);
            services.AddSingleton(contentDefinitionManager.Object);
            services.AddSingleton(handleManager.Object);
            services.AddSingleton(permissionService.Object);
            services.AddSingleton(Session.Object);
            services.AddSingleton<IHtmlSanitizerService>(new ScriptRemovingSanitizer());
            _listed.Add(Menu);
            services.AddAdminContentList(ContentManager, options => QueriedOptions = options, _listed);

            Services = services.BuildServiceProvider();
        }

        public ContentItem Menu { get; }

        public ContentOptionsViewModel QueriedOptions { get; private set; }

        public Mock<IContentManager> ContentManager { get; } = new();

        public Mock<YSession> Session { get; } = new();

        public ServiceProvider Services { get; }

        /// <summary>
        /// Gives the menu a draft, which is then its latest version.
        /// </summary>
        /// <param name="published">Whether the menu has a published version too.</param>
        /// <param name="items">The JSON of the draft's items.</param>
        public void AddDraft(bool published = true, string items = null)
        {
            var draft = new ContentItem
            {
                ContentItemId = "menu-1",
                ContentItemVersionId = "version-2",
                ContentType = "Menu",
                DisplayText = DraftTitle,
                Latest = true,
            };

            if (items is not null)
            {
                ContentManager.Setup(manager => manager.GetAsync("menu-1", VersionOptions.Draft)).ReturnsAsync(draft);
                ((JsonObject)draft.Content)["MenuItemsListPart"] = new JsonObject { [nameof(MenuItems)] = JsonNode.Parse(items) };
                ContentManager.Setup(manager => manager.GetAsync("menu-1", VersionOptions.DraftRequired)).ReturnsAsync(draft);
            }

            Menu.Latest = false;
            _listed[0] = draft;
            ContentManager.Setup(manager => manager.GetAsync("menu-1", VersionOptions.Latest)).ReturnsAsync(draft);
            ContentManager.Setup(manager => manager.GetAsync("menu-1", VersionOptions.Published)).ReturnsAsync(published ? Menu : null);
        }

        public JsonArray MenuItems
            => ((JsonObject)Menu.Content)["MenuItemsListPart"][nameof(MenuItems)].AsArray();

        public void VerifyNothingSaved()
        {
            ContentManager.Verify(manager => manager.GetAsync(It.IsAny<string>(), VersionOptions.DraftRequired), Times.Never);
            ContentManager.Verify(manager => manager.UpdateAsync(It.IsAny<ContentItem>()), Times.Never);
            ContentManager.Verify(manager => manager.SaveDraftAsync(It.IsAny<ContentItem>()), Times.Never);
            ContentManager.Verify(manager => manager.PublishAsync(It.IsAny<ContentItem>()), Times.Never);
        }
    }

    /// <summary>
    /// Stands in for the HTML sanitizer: it removes a link whose address runs a script, as the real one does.
    /// </summary>
    private sealed class ScriptRemovingSanitizer : IHtmlSanitizerService
    {
        public string Sanitize(string html)
        {
            return html.Contains("javascript:", StringComparison.OrdinalIgnoreCase)
                ? "<a></a>"
                : html;
        }
    }
}
