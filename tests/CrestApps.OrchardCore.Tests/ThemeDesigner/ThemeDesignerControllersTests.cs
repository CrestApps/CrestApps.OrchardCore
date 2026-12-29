using System.Security.Claims;
using System.Text.Encodings.Web;
using CrestApps.OrchardCore.ThemeDesigner.Controllers;
using CrestApps.OrchardCore.ThemeDesigner.Models;
using CrestApps.OrchardCore.ThemeDesigner.Services;
using CrestApps.OrchardCore.ThemeDesigner.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Localization;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using OrchardCore.DisplayManagement;
using OrchardCore.DisplayManagement.ModelBinding;
using OrchardCore.DisplayManagement.Notify;

namespace CrestApps.OrchardCore.Tests.ThemeDesigner;

/// <summary>
/// What the pages do with what a designer sends, over the real services.
/// </summary>
public sealed class ThemeDesignerControllersTests : IAsyncLifetime
{
    private ThemeDesignHarness _harness;

    public async ValueTask InitializeAsync()
        => _harness = await ThemeDesignHarness.CreateAsync();

    public ValueTask DisposeAsync()
        => _harness.DisposeAsync();

    [Fact]
    public async Task EditPost_AnItemSomeoneTookOutMeanwhile_KeepsWhatWasTypedAndSavesItTheSecondTime()
    {
        // Arrange
        var menu = (await _harness.SaveTemplateAsync("Menu", "<ul>one</ul>")).Id;
        var revision = (await _harness.FindTemplateAsync("Menu")).Revision;
        await _harness.Items.RemoveAsync(_harness.ProfileId, menu);
        await _harness.CommitAsync();
        var controller = CreateItemsController(item => item.Content = "<ul>typed</ul>");

        // Act
        var first = await controller.EditPost(_harness.ProfileId, menu, null, null, null, revision, "Save");
        await _harness.CommitAsync();
        var afterFirst = await _harness.FindTemplateAsync("Menu");
        controller.ModelState.Clear();
        var second = await controller.EditPost(_harness.ProfileId, menu, null, null, null, string.Empty, "Save", addBack: true);
        await _harness.CommitAsync();

        // Assert
        var model = Assert.IsType<ThemeProfileItemEditViewModel>(Assert.IsType<ViewResult>(first).Model);
        Assert.True(model.HasConflict);
        Assert.Null(model.Revision);
        Assert.Equal("<ul>typed</ul>", model.Item.Content);
        Assert.Null(afterFirst);
        Assert.IsType<RedirectToActionResult>(second);
        Assert.Equal((menu, "<ul>typed</ul>"), ((await _harness.FindTemplateAsync("Menu")).ItemId, (await _harness.FindTemplateAsync("Menu")).Content));
    }

    [Fact]
    public async Task EditPost_WithoutARevisionOfAnItemSomeoneTookOut_IsNotAddedBackWithoutSayingSo()
    {
        // Arrange
        var menu = (await _harness.SaveTemplateAsync("Menu", "<ul></ul>")).Id;
        await _harness.Items.RemoveAsync(_harness.ProfileId, menu);
        await _harness.CommitAsync();

        // Act
        var result = await CreateItemsController(item => item.Description = "typed").EditPost(_harness.ProfileId, menu, null, null, null, null, "Save");
        await _harness.CommitAsync();

        // Assert
        Assert.True(Assert.IsType<ThemeProfileItemEditViewModel>(Assert.IsType<ViewResult>(result).Model).HasConflict);
        Assert.Empty((await _harness.GetContentAsync()).Items);
    }

    [Fact]
    public async Task Move_WhenOneOfTheWidgetsThatShiftCantBeSaved_MovesNone()
    {
        // Arrange: two widgets have the same order, so putting a third one between them gives the last a new order. That one
        // has no layer, so it can't be saved.
        await _harness.AddLayerAsync();
        await _harness.SaveAsync(_harness.CreateWidget("First"));
        var last = (await _harness.SaveAsync(_harness.CreateWidget("Last"))).Id;
        var moved = (await _harness.SaveAsync(_harness.CreateWidget("Moved", "Header"))).Id;
        var profile = await _harness.Store.FindAsync(_harness.ProfileId);
        var stuck = profile.Items.Find(item => item.ItemId == last);
        var widget = _harness.Widgets.Read(stuck);
        widget.Layer = null;
        _harness.Widgets.Write(stuck, widget);
        await _harness.Store.SaveAsync(profile);
        await _harness.CommitAsync();

        using var controller = new ThemeWidgetsController(
            _harness.Profiles,
            _harness.Items,
            new ServiceCollection().AddSingleton(_harness.Widgets).BuildServiceProvider());

        // Act
        var result = await controller.Move(_harness.ProfileId, moved, "Footer", 1);
        await _harness.CommitAsync();

        // Assert
        Assert.IsType<ConflictObjectResult>(result);
        Assert.Equal("Header", _harness.Widgets.Read((await _harness.GetContentAsync()).FindById(moved)).Zone);
    }

    [Fact]
    public async Task ZonesPage_ZonesOfTheLayoutThatAreOnTheList_AreNotOfferedAsMissing()
    {
        // Arrange
        await _harness.SetLiveTemplateAsync("Layout", """{% render_section "Header" %}{% render_section "Messages" %}{% render_section "Footer" %}""");
        Assert.Empty(await _harness.Zones.SaveSiteListAsync(["footer", "Aside"]));
        var authorization = new Mock<IAuthorizationService>();
        authorization
            .Setup(service => service.AuthorizeAsync(It.IsAny<ClaimsPrincipal>(), It.IsAny<object>(), It.IsAny<IEnumerable<IAuthorizationRequirement>>()))
            .ReturnsAsync(AuthorizationResult.Success());

        using var controller = new ThemeZonesController(
            authorization.Object,
            new ServiceCollection().AddSingleton(_harness.Zones).BuildServiceProvider(),
            Mock.Of<INotifier>(),
            Mock.Of<IHtmlLocalizer<ThemeZonesController>>())
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() },
            Url = CreateUrlHelper(),
        };

        // Act
        var result = await controller.Index(returnUrl: null);

        // Assert
        var model = Assert.IsType<ThemeZonesViewModel>(Assert.IsType<ViewResult>(result).Model);
        Assert.Equal("footer, Aside", model.Zones);
        Assert.Equal(["Header", "Messages"], model.LayoutZones);
    }

    [Fact]
    public async Task PublishPost_OpensTheListOfProfiles()
    {
        // Arrange
        await _harness.SaveTemplateAsync("Menu", "<ul></ul>");
        using var controller = CreateDesignerController();

        // Act: with a plan that is out of date, then with the right one.
        var refused = await controller.PublishPost(_harness.ProfileId, "another plan");
        var published = await controller.PublishPost(_harness.ProfileId, (await _harness.Publisher.GetPlanAsync(_harness.ProfileId)).Token);

        // Assert
        Assert.Equal(nameof(ThemeDesignerController.Publish), Assert.IsType<RedirectToActionResult>(refused).ActionName);
        AssertOpensTheProfiles(published);
    }

    [Fact]
    public async Task Restore_OpensTheListOfProfilesOnlyWhenItPublishes()
    {
        // Arrange
        await _harness.SaveTemplateAsync("Menu", "<ul>one</ul>");
        await _harness.PublishAsync();
        await _harness.SaveTemplateAsync("Menu", "<ul>two</ul>");
        await _harness.PublishAsync();
        var first = (await _harness.Publisher.ListVersionsAsync(_harness.ProfileId, 1, 1)).Versions[0].VersionId;
        using var controller = CreateDesignerController();

        // Act
        var restored = await controller.Restore(_harness.ProfileId, first, publish: false);
        await _harness.CommitAsync();
        var published = await controller.Restore(_harness.ProfileId, first, publish: true);

        // Assert
        Assert.Equal("ThemeProfileItems", Assert.IsType<RedirectToActionResult>(restored).ControllerName);
        AssertOpensTheProfiles(published);
    }

    [Fact]
    public async Task PublishAndRestore_SayWhichWidgetsNoPageShows()
    {
        // Arrange
        await _harness.AddLayerAsync();
        await _harness.SaveAsync(_harness.CreateWidget("Banner"));
        await _harness.CommitAsync();
        await _harness.SiteLayers.UpdateAsync(new());
        var notifier = new Mock<INotifier>();
        using var controller = CreateDesignerController(notifier.Object);

        // Act
        await controller.PublishPost(_harness.ProfileId, (await _harness.Publisher.GetPlanAsync(_harness.ProfileId)).Token);
        await _harness.CommitAsync();
        var version = (await _harness.Publisher.ListVersionsAsync(_harness.ProfileId, 0, 1)).Versions[0].VersionId;
        await controller.Restore(_harness.ProfileId, version, publish: true);

        // Assert
        notifier.Verify(notify => notify.AddAsync(NotifyType.Success, It.IsAny<LocalizedHtmlString>()), Times.Exactly(2));
        notifier.Verify(notify => notify.AddAsync(NotifyType.Warning, It.Is<LocalizedHtmlString>(message => Render(message).Contains("Banner"))), Times.Exactly(2));
    }

    private static string Render(LocalizedHtmlString message)
    {
        using var writer = new StringWriter();

        message.WriteTo(writer, HtmlEncoder.Default);

        return writer.ToString();
    }

    private static void AssertOpensTheProfiles(IActionResult result)
    {
        var redirect = Assert.IsType<RedirectToActionResult>(result);

        Assert.Equal((nameof(ThemeDesignerController.Index), null), (redirect.ActionName, redirect.ControllerName));
    }

    private ThemeDesignerController CreateDesignerController(INotifier notifier = null)
        => new(
            _harness.Profiles,
            _harness.Items,
            _harness.Publisher,
            notifier ?? Mock.Of<INotifier>(),
            new HtmlLocalizer<ThemeDesignerController>(new PlainHtmlLocalizerFactory()),
            ThemeDesignHarness.Localizer<ThemeDesignerController>());

    private ThemeProfileItemsController CreateItemsController(Action<ThemeProfileItem> type)
    {
        var editor = new Mock<IDisplayManager<ThemeProfileItem>>();

        editor
            .Setup(manager => manager.UpdateEditorAsync(It.IsAny<ThemeProfileItem>(), It.IsAny<IUpdateModel>(), It.IsAny<bool>(), It.IsAny<string>(), It.IsAny<string>()))
            .Callback<ThemeProfileItem, IUpdateModel, bool, string, string>((item, _, _, _, _) => type(item));

        return new ThemeProfileItemsController(
            _harness.Profiles,
            _harness.Items,
            Mock.Of<IThemeFileTemplates>(),
            Mock.Of<IThemeShapeExplorer>(),
            editor.Object,
            Mock.Of<IUpdateModelAccessor>(),
            Mock.Of<INotifier>(),
            new HtmlLocalizer<ThemeProfileItemsController>(new PlainHtmlLocalizerFactory()),
            ThemeDesignHarness.Localizer<ThemeProfileItemsController>())
        {
            Url = CreateUrlHelper(),
        };
    }

    private static IUrlHelper CreateUrlHelper()
    {
        var url = new Mock<IUrlHelper>();

        url.Setup(helper => helper.IsLocalUrl(It.IsAny<string>())).Returns(false);

        return url.Object;
    }

    private sealed class PlainHtmlLocalizerFactory : IHtmlLocalizerFactory
    {
        public IHtmlLocalizer Create(Type resourceSource)
            => new HtmlLocalizer(ThemeDesignHarness.Localizer<ThemeDesignerControllersTests>());

        public IHtmlLocalizer Create(string baseName, string location)
            => Create(null);
    }
}
