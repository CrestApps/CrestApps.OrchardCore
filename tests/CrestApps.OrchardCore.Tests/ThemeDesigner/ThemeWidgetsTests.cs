using CrestApps.OrchardCore.ThemeDesigner.Models;
using CrestApps.OrchardCore.ThemeDesigner.Services;
using Moq;
using OrchardCore.Contents;
using OrchardCore.DisplayManagement;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.ModelBinding;
using OrchardCore.DisplayManagement.Shapes;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.DisplayManagement.Zones;
using OrchardCore.Security.Permissions;
using LayersPermissions = OrchardCore.Layers.Permissions;

namespace CrestApps.OrchardCore.Tests.ThemeDesigner;

/// <summary>
/// Widgets are items of a profile like any other: published, restored and rolled back with it. Someone needs the
/// permissions for the widget's content type besides the one for layers.
/// </summary>
public sealed class ThemeWidgetsTests : IAsyncLifetime
{
    private ThemeDesignHarness _harness;

    public async ValueTask InitializeAsync()
    {
        _harness = await ThemeDesignHarness.CreateAsync();
        await _harness.AddLayerAsync();
    }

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
    [InlineData(new double[] { 0, 1, 2 }, 2, 1, new double[] { 0, 1, 0.5 }, 1)]
    [InlineData(new double[] { 0, 1, 2 }, 0, 2, new double[] { 3, 1, 2 }, 1)]
    [InlineData(new double[] { 0.5, 1, 2 }, 1, 0, new double[] { 0.5, 0, 2 }, 1)]
    [InlineData(new double[] { 0, 0, 0 }, 2, 1, new double[] { 0, 2, 1 }, 2)]
    public void Place_AWidgetAmongOthers_ChangesNoMoreThanItNeeds(double[] before, int moved, int index, double[] after, int changes)
    {
        // Arrange: names in their order, which decides between widgets of the same order.
        var items = before.Select((position, i) =>
        {
            var item = _harness.CreateWidget($"Widget {i}", position: position);
            item.ItemId = $"widget-{i}";

            return item;
        }).ToArray();

        // Act
        var changed = _harness.Widgets.Place(new ThemeProfileContent(items), items[moved].ItemId, "Footer", index);

        // Assert
        Assert.Equal(changes, changed.Count);
        Assert.Equal(after, items.Select(item => _harness.Widgets.Read(changed.FirstOrDefault(other => other.ItemId == item.ItemId) ?? item).Position));
    }

    [Fact]
    public void Place_InAnotherZone_GoesAfterItsLastWidget()
    {
        // Arrange
        var moved = _harness.CreateWidget("Moved", "Header");
        moved.ItemId = "moved";
        var content = new ThemeProfileContent([moved, _harness.CreateWidget("Other", "Footer", position: 4)]);

        // Act
        var widget = _harness.Widgets.Read(Assert.Single(_harness.Widgets.Place(content, "moved", "Footer", 9)));

        // Assert
        Assert.Equal(("Footer", 5d), (widget.Zone, widget.Position));
        Assert.Empty(_harness.Widgets.Place(content, "gone", "Footer", 0));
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
        Assert.Empty((await _harness.GetContentAsync()).OfKind(ThemeProfileItemKinds.Widget));
    }

    [Fact]
    public async Task SaveAsync_WithoutPermissionForTheContentType_IsRefused()
    {
        // Arrange
        _harness.SignInWith([LayersPermissions.ManageLayers]);

        // Act
        var result = await _harness.SaveAsync(_harness.CreateWidget("Banner"));

        // Assert
        Assert.Contains("you may not edit content of the type 'Notice'", Assert.Single(result.Errors));
    }

    [Fact]
    public async Task PublishAsync_WithoutPermissionToPublishTheContentType_IsRefused()
    {
        // Arrange
        Permission[] permissions = [LayersPermissions.ManageLayers, CommonPermissions.EditContent];
        _harness.SignInWith(permissions);
        Assert.Empty((await _harness.SaveAsync(_harness.CreateWidget("Banner"))).Errors);

        // Act
        var result = await _harness.PublishAsync();

        // Assert
        Assert.Contains("you may not publish content of the type 'Notice'", Assert.Single(result.Errors));
        Assert.Null((await _harness.Store.GetPublishedAsync()).ProfileId);
    }

    [Fact]
    public async Task PublishAsync_TakingAWidgetOffTheSite_NeedsThePermissionToPublishItsContent()
    {
        // Arrange
        var banner = (await _harness.SaveAsync(_harness.CreateWidget("Banner"))).Id;
        Assert.Empty((await _harness.PublishAsync()).Errors);
        _harness.SignInWith([LayersPermissions.ManageLayers, CommonPermissions.EditContent]);
        Assert.Empty((await _harness.Items.RemoveAsync(_harness.ProfileId, banner)).Errors);
        await _harness.CommitAsync();

        // Act
        var published = await _harness.PublishAsync();
        var unpublished = await _harness.Publisher.UnpublishAsync();
        await _harness.CommitAsync();

        // Assert
        Assert.Contains("you may not publish content of the type 'Notice'", Assert.Single(published.Errors));
        Assert.Contains("you may not publish content of the type 'Notice'", Assert.Single(unpublished.Errors));
        Assert.Single(_harness.Widgets.List((await _harness.Store.GetPublishedAsync()).Content));
    }

    [Fact]
    public async Task RemoveAsync_WithoutPermissionForTheContentType_IsRefused()
    {
        // Arrange
        var banner = (await _harness.SaveAsync(_harness.CreateWidget("Banner"))).Id;
        _harness.SignInWith([LayersPermissions.ManageLayers]);

        // Act
        var result = await _harness.Items.RemoveAsync(_harness.ProfileId, banner);

        // Assert
        Assert.Contains("you may not edit content of the type 'Notice'", Assert.Single(result.Errors));
    }

    [Fact]
    public async Task EditAsync_WithoutPermissionForTheContentType_DoesNotShowTheContent()
    {
        // Arrange: building the editor of the content would ask for the service that isn't there.
        _harness.SignInWith([LayersPermissions.ManageLayers]);
        var driver = _harness.CreateWidgetDriver(new Mock<IServiceProvider>(MockBehavior.Strict).Object);
        var shape = new Shape();

        // Act
        var result = await driver.EditAsync(
            _harness.CreateWidget("Banner"),
            new BuildEditorContext(shape, string.Empty, isNew: false, string.Empty, Mock.Of<IShapeFactory>(), new ZoneHolding(() => new ValueTask<IShape>(new Shape())), Mock.Of<IUpdateModel>()));

        // Assert
        Assert.IsType<ShapeResult>(result, exactMatch: false);
    }

    /// <summary>
    /// Orchard Core finds the zone of a layout by its exact name, so a widget in 'header' would be in the admin's list and
    /// on no page.
    /// </summary>
    [Theory]
    [InlineData("header", "Header")]
    [InlineData(" FOOTER ", "Footer")]
    [InlineData("Attic", "Attic")]
    public async Task SaveAsync_AZoneInOtherCapitals_IsTheOneTheLayoutRenders(string zone, string expected)
    {
        // Arrange
        Assert.Empty(await _harness.Zones.SaveSiteListAsync(["Header", "Footer"]));

        // Act
        var result = await _harness.SaveAsync(_harness.CreateWidget("Banner", zone));

        // Assert
        Assert.Empty(result.Errors);
        Assert.Equal(expected, _harness.Widgets.Read((await _harness.GetContentAsync()).FindById(result.Id)).Zone);
    }

    /// <summary>
    /// The site's list is typed by hand, so the layout has the last word on how a zone is written.
    /// </summary>
    [Theory]
    [InlineData("Header", "Header")]
    [InlineData("header", "Header")]
    [InlineData("aside", "ASIDE")]
    public async Task SaveAsync_WhenTheSiteListWritesTheZoneInAnotherWay_KeepsTheOneTheLayoutRenders(string zone, string expected)
    {
        // Arrange: the layout doesn't render the last one, so there the list counts.
        await _harness.SetLiveTemplateAsync("Layout", """{% render_section "Header" %}{% render_section "Footer" %}""");
        Assert.Empty(await _harness.Zones.SaveSiteListAsync(["footer", "header", "ASIDE"]));

        // Act
        var result = await _harness.SaveAsync(_harness.CreateWidget("Banner", zone));

        // Assert
        var content = await _harness.GetContentAsync();

        Assert.Empty(result.Errors);
        Assert.Equal(expected, _harness.Widgets.Read(content.FindById(result.Id)).Zone);
        Assert.Equal(["Footer", "Header", "ASIDE", "Content"], (await _harness.Zones.ListAsync(content.Items)).Names);
    }

    [Fact]
    public async Task DeleteAsync_AProfileWithAWidget_NeedsThePermissionToEditItsContent()
    {
        // Arrange
        await _harness.SaveAsync(_harness.CreateWidget("Banner"));
        _harness.SignInWith([LayersPermissions.ManageLayers]);

        // Act
        var refused = await _harness.Profiles.DeleteAsync(_harness.ProfileId);
        var kept = await _harness.Store.FindAsync(_harness.ProfileId);

        _harness.SignInWith([LayersPermissions.ManageLayers, CommonPermissions.EditContent]);
        var accepted = await _harness.Profiles.DeleteAsync(_harness.ProfileId);

        // Assert
        Assert.Contains("you may not edit content of the type 'Notice'", Assert.Single(refused.Errors));
        Assert.NotNull(kept);
        Assert.Empty(accepted.Errors);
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
