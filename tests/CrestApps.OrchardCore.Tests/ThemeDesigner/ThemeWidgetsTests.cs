using CrestApps.OrchardCore.ThemeDesigner.Models;
using CrestApps.OrchardCore.ThemeDesigner.Services;
using CrestApps.OrchardCore.ThemeDesigner.ViewModels;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Display;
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
        Assert.Empty(_harness.Widgets.List((await _harness.Store.GetPublishedAsync(TestContext.Current.CancellationToken)).Content));

        // Act
        var result = await _harness.PublishAsync();

        // Assert
        Assert.Empty(result.Errors);
        var (item, widget) = Assert.Single(_harness.Widgets.List((await _harness.Store.GetPublishedAsync(TestContext.Current.CancellationToken)).Content));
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

        var versions = await _harness.Items.ListVersionsAsync(_harness.ProfileId, item.ItemId, 0, 10, TestContext.Current.CancellationToken);

        // Act
        var result = await _harness.Items.RollBackAsync(versions.Versions[1].VersionId, TestContext.Current.CancellationToken);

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

    /// <summary>
    /// The list of a profile has the widgets as a page shows them: by zone, in the order of the site's list, then by order.
    /// </summary>
    [Fact]
    public async Task ListAsync_Widgets_AreInTheOrderOfTheirZonesAndThenTheirOwn()
    {
        // Arrange
        Assert.Empty(await _harness.Zones.SaveSiteListAsync(["Header", "Content", "Footer"], TestContext.Current.CancellationToken));
        await _harness.SaveAsync(_harness.CreateWidget("Address", "Footer", position: 2));
        await _harness.SaveAsync(_harness.CreateWidget("Hours", "Footer", position: 1.5));
        await _harness.SaveAsync(_harness.CreateWidget("Banner", "Header", position: 7));
        await _harness.SaveAsync(_harness.CreateWidget("Attic", "Attic", position: -1));
        await _harness.SaveAsync(_harness.CreateWidget("Contact", "Footer", position: 1.5));
        await _harness.SaveTemplateAsync("Menu", "<ul></ul>");
        var unreadable = new ThemeProfileItem { Kind = ThemeProfileItemKinds.Widget, Name = "A broken one" };
        await _harness.SaveAsync(unreadable);

        // Act
        var all = await _harness.Items.ListAsync(_harness.ProfileId, cancellationToken: TestContext.Current.CancellationToken);
        var widgets = await _harness.Items.ListAsync(_harness.ProfileId, kind: ThemeProfileItemKinds.Widget, cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(["Banner", "Contact", "Hours", "Address", "Attic", "A broken one"], widgets.Select(row => row.Item.Name));
        Assert.Equal(["Menu", .. widgets.Select(row => row.Item.Name)], all.Select(row => row.Item.Name));
    }

    [Theory]
    [InlineData("Footer", 5)]
    [InlineData("footer ", 5)]
    [InlineData("Header", 0)]
    public async Task UpdateAsync_WithoutAnOrder_PutsTheWidgetLastInItsZone(string zone, double expected)
    {
        // Arrange: its own order doesn't count.
        var edited = _harness.CreateWidget("Edited", "Footer", position: 9);
        edited.ItemId = (await _harness.SaveAsync(edited)).Id;
        await _harness.SaveAsync(_harness.CreateWidget("Other", "Footer", position: 4.5));
        var updater = new Mock<IUpdateModel>();
        updater.Setup(model => model.ModelState).Returns(new ModelStateDictionary());
        updater
            .Setup(model => model.TryUpdateModelAsync(It.IsAny<ThemeWidgetEditViewModel>(), It.IsAny<string>()))
            .Callback<ThemeWidgetEditViewModel, string>((model, _) => (model.Name, model.Zone, model.Layer) = ("Edited", zone, ThemeDesignHarness.LayerName))
            .ReturnsAsync(true);
        var contentEditor = new Mock<IContentItemDisplayManager>();
        contentEditor
            .Setup(manager => manager.UpdateEditorAsync(It.IsAny<ContentItem>(), It.IsAny<IUpdateModel>(), It.IsAny<bool>(), It.IsAny<string>(), It.IsAny<string>()))
            .ReturnsAsync(new Shape());
        var driver = _harness.CreateWidgetDriver(contentEditor.Object);

        // Act
        await driver.UpdateAsync(
            edited,
            new UpdateEditorContext(new Shape(), string.Empty, isNew: false, string.Empty, Mock.Of<IShapeFactory>(), new ZoneHolding(() => new ValueTask<IShape>(new Shape())), updater.Object));

        // Assert
        Assert.Equal(expected, _harness.Widgets.Read(edited).Position);
    }

    /// <summary>
    /// Visitors see the published version of a widget of the site, also while its draft is in another zone.
    /// </summary>
    [Fact]
    public async Task SaveSiteListAsync_WithoutTheZoneOfAPublishedSiteWidgetWhoseDraftMoved_IsRefused()
    {
        // Arrange
        Assert.Empty(await _harness.Zones.SaveSiteListAsync(["Footer", "Aside"], TestContext.Current.CancellationToken));
        _harness.SiteWidgets.Add(new() { Zone = "Aside", ContentItem = new() { ContentItemId = "moved", Published = true } });
        _harness.SiteWidgets.Add(new() { Zone = "Footer", ContentItem = new() { ContentItemId = "moved", Latest = true } });

        // Act
        var errors = await _harness.Zones.SaveSiteListAsync(["Footer"], TestContext.Current.CancellationToken);

        // Assert
        Assert.Contains("'Aside' has to stay", Assert.Single(errors));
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
        Assert.Null((await _harness.Store.GetPublishedAsync(TestContext.Current.CancellationToken)).ProfileId);
    }

    [Fact]
    public async Task PublishAsync_TakingAWidgetOffTheSite_NeedsThePermissionToPublishItsContent()
    {
        // Arrange
        var banner = (await _harness.SaveAsync(_harness.CreateWidget("Banner"))).Id;
        Assert.Empty((await _harness.PublishAsync()).Errors);
        _harness.SignInWith([LayersPermissions.ManageLayers, CommonPermissions.EditContent]);
        Assert.Empty((await _harness.Items.RemoveAsync(_harness.ProfileId, banner, TestContext.Current.CancellationToken)).Errors);
        await _harness.CommitAsync();

        // Act
        var published = await _harness.PublishAsync();
        var unpublished = await _harness.Publisher.UnpublishAsync(TestContext.Current.CancellationToken);
        await _harness.CommitAsync();

        // Assert
        Assert.Contains("you may not publish content of the type 'Notice'", Assert.Single(published.Errors));
        Assert.Contains("you may not publish content of the type 'Notice'", Assert.Single(unpublished.Errors));
        Assert.Single(_harness.Widgets.List((await _harness.Store.GetPublishedAsync(TestContext.Current.CancellationToken)).Content));
    }

    [Fact]
    public async Task RemoveAsync_WithoutPermissionForTheContentType_IsRefused()
    {
        // Arrange
        var banner = (await _harness.SaveAsync(_harness.CreateWidget("Banner"))).Id;
        _harness.SignInWith([LayersPermissions.ManageLayers]);

        // Act
        var result = await _harness.Items.RemoveAsync(_harness.ProfileId, banner, TestContext.Current.CancellationToken);

        // Assert
        Assert.Contains("you may not edit content of the type 'Notice'", Assert.Single(result.Errors));
    }

    [Fact]
    public async Task EditAsync_WithoutPermissionForTheContentType_DoesNotShowTheContent()
    {
        // Arrange: building the editor of the content would call the display manager, which refuses every call.
        _harness.SignInWith([LayersPermissions.ManageLayers]);
        var driver = _harness.CreateWidgetDriver(new Mock<IContentItemDisplayManager>(MockBehavior.Strict).Object);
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
        Assert.Empty(await _harness.Zones.SaveSiteListAsync(["Header", "Footer"], TestContext.Current.CancellationToken));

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
        Assert.Empty(await _harness.Zones.SaveSiteListAsync(["footer", "header", "ASIDE"], TestContext.Current.CancellationToken));

        // Act
        var result = await _harness.SaveAsync(_harness.CreateWidget("Banner", zone));

        // Assert
        var content = await _harness.GetContentAsync();

        Assert.Empty(result.Errors);
        Assert.Equal(expected, _harness.Widgets.Read(content.FindById(result.Id)).Zone);
        Assert.Equal(["Footer", "Header", "ASIDE", "Content"], (await _harness.Zones.GetZonesAsync(content.Items)).Names);
    }

    [Fact]
    public async Task DeleteAsync_AProfileWithAWidget_NeedsThePermissionToEditItsContent()
    {
        // Arrange
        await _harness.SaveAsync(_harness.CreateWidget("Banner"));
        _harness.SignInWith([LayersPermissions.ManageLayers]);

        // Act
        var refused = await _harness.Profiles.DeleteAsync(_harness.ProfileId, TestContext.Current.CancellationToken);
        var kept = await _harness.Store.FindAsync(_harness.ProfileId, TestContext.Current.CancellationToken);

        _harness.SignInWith([LayersPermissions.ManageLayers, CommonPermissions.EditContent]);
        var accepted = await _harness.Profiles.DeleteAsync(_harness.ProfileId, TestContext.Current.CancellationToken);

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
        Assert.Single(_harness.Widgets.List((await _harness.Store.GetPublishedAsync(TestContext.Current.CancellationToken)).Content));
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
