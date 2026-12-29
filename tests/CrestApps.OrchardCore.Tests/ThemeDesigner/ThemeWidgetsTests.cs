using CrestApps.OrchardCore.ThemeDesigner;
using CrestApps.OrchardCore.ThemeDesigner.Models;
using CrestApps.OrchardCore.ThemeDesigner.Services;
using OrchardCore.Contents;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Tests.ThemeDesigner;

/// <summary>
/// Widgets are items of a profile like any other: published, restored and rolled back with it. Someone needs the
/// permissions for the widget's content type besides the one for the widgets of profiles.
/// </summary>
public sealed class ThemeWidgetsTests : IAsyncLifetime
{
    private ThemeDesignHarness _harness;

    public async ValueTask InitializeAsync()
        => _harness = await ThemeDesignHarness.CreateAsync();

    public ValueTask DisposeAsync()
        => _harness.DisposeAsync();

    [Fact]
    public async Task PublishAsync_AWidget_IsPublishedWithItsZoneAndContent()
    {
        // Arrange
        Assert.Empty((await _harness.SaveAsync(_harness.CreateWidget("Opening hours", "Footer"))).Errors);
        Assert.Empty(_harness.Widgets.List((await _harness.Store.GetPublishedAsync()).Content));

        // Act
        var result = await _harness.PublishAsync();

        // Assert
        Assert.Empty(result.Errors);
        var (item, widget) = Assert.Single(_harness.Widgets.List((await _harness.Store.GetPublishedAsync()).Content));
        Assert.Equal("Opening hours", item.Name);
        Assert.Equal(("Footer", ThemeDesignHarness.WidgetType, "content-Opening hours"), (widget.Zone, widget.ContentItem.ContentType, widget.ContentItem.ContentItemId));
    }

    [Fact]
    public async Task RollBackAsync_AWidget_GoesBackToItsZone()
    {
        // Arrange
        var item = _harness.CreateWidget("Banner", "Header");
        item.ItemId = (await _harness.SaveAsync(item)).Id;

        var changed = _harness.CreateWidget("Banner", "Footer");
        changed.ItemId = item.ItemId;
        Assert.Empty((await _harness.SaveAsync(changed)).Errors);

        var versions = await _harness.Items.ListVersionsAsync(_harness.ProfileId, item.ItemId, 0, 10);

        // Act
        var result = await _harness.Items.RollBackAsync(versions.Versions[1].VersionId);

        // Assert
        Assert.Empty(result.Errors);
        Assert.Equal("Header", _harness.Widgets.Read((await _harness.GetContentAsync()).FindById(item.ItemId)).Zone);
    }

    [Fact]
    public async Task List_SeveralWidgets_AreInTheirOrderAndMayShareAName()
    {
        // Arrange
        await _harness.SaveAsync(_harness.CreateWidget("Same", position: 2));
        await _harness.SaveAsync(_harness.CreateWidget("Same", position: 1));

        // Act
        var widgets = _harness.Widgets.List(await _harness.GetContentAsync());

        // Assert
        Assert.Equal([1, 2], widgets.Select(entry => entry.Widget.Position));
    }

    [Theory]
    [InlineData("", "Footer", "Enter a name")]
    [InlineData("Banner", " ", "Choose the zone")]
    public async Task SaveAsync_WithoutANameOrZone_IsRefused(string name, string zone, string error)
    {
        // Act
        var result = await _harness.SaveAsync(_harness.CreateWidget(name, zone));

        // Assert
        Assert.Contains(result.Errors, message => message.Contains(error, StringComparison.Ordinal));
        Assert.Empty((await _harness.GetContentAsync()).Items);
    }

    [Fact]
    public async Task SaveAsync_WithoutPermissionForTheContentType_IsRefused()
    {
        // Arrange
        _harness.SignInWith([ThemeDesignerPermissions.ManageWidgets]);

        // Act
        var result = await _harness.SaveAsync(_harness.CreateWidget("Banner"));

        // Assert
        Assert.Contains("you may not edit content of the type 'Notice'", Assert.Single(result.Errors));
    }

    [Fact]
    public async Task PublishAsync_WithoutPermissionToPublishTheContentType_IsRefused()
    {
        // Arrange
        Permission[] permissions = [ThemeDesignerPermissions.ManageWidgets, CommonPermissions.EditContent];
        _harness.SignInWith(permissions);
        Assert.Empty((await _harness.SaveAsync(_harness.CreateWidget("Banner"))).Errors);

        // Act
        var result = await _harness.PublishAsync();

        // Assert
        Assert.Contains("you may not publish content of the type 'Notice'", Assert.Single(result.Errors));
        Assert.Null((await _harness.Store.GetPublishedAsync()).ProfileId);
    }

    [Fact]
    public async Task PublishAsync_AWidgetWhoseTypeIsGone_IsKeptForWhenTheTypeIsBack()
    {
        // Arrange
        await _harness.SaveAsync(_harness.CreateWidget("Banner"));
        var type = _harness.ContentTypes[ThemeDesignHarness.WidgetType];
        _harness.ContentTypes.Clear();

        // Act
        var result = await _harness.PublishAsync();

        // Assert
        Assert.Empty(result.Errors);
        Assert.Single(_harness.Widgets.List((await _harness.Store.GetPublishedAsync()).Content));
        Assert.Null(await _harness.Widgets.GetTypeAsync(ThemeDesignHarness.WidgetType));

        _harness.ContentTypes[ThemeDesignHarness.WidgetType] = type;
        Assert.NotNull(await _harness.Widgets.GetTypeAsync(ThemeDesignHarness.WidgetType));
    }

    [Fact]
    public void Read_AConditionOfAFeatureThatIsOff_NeverShowsTheWidget()
    {
        // Arrange
        var item = _harness.CreateWidget("Banner");
        item.Properties["Rule"]["Conditions"] = new System.Text.Json.Nodes.JsonArray(new System.Text.Json.Nodes.JsonObject { ["$type"] = "Gone.Condition, Gone" });

        // Act & Assert
        Assert.Null(_harness.Widgets.Read(item));
        Assert.Empty(_harness.Widgets.List(new ThemeProfileContent([item])));
    }

    [Fact]
    public void FindZones_ALiquidOrRazorLayout_ListsWhatItRenders()
    {
        // Arrange
        const string layout =
            """
            {% render_section "Header", required: false %}{%- render_section name: "Navigation" -%}{% render_body %}
            @await RenderSectionAsync("Footer", required: false) @RenderSection(name: "Aside") @await RenderBodyAsync()
            """;

        // Act & Assert
        Assert.Equal(["Header", "Navigation", "Footer", "Aside"], ThemeZones.Find(layout));
        Assert.Empty(ThemeZones.Find(null));
    }
}
