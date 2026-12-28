using System.Security.Claims;
using CrestApps.Core;
using CrestApps.Core.AI.Mcp;
using CrestApps.Core.AI.Mcp.Models;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.AI.Mcp.Controllers;
using CrestApps.OrchardCore.AI.Mcp.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Localization;
using Microsoft.Extensions.Localization;
using Moq;
using OrchardCore.Admin;
using OrchardCore.DisplayManagement.Notify;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Tests.AI.Access;

/// <summary>
/// The tools page of a remote MCP connection pins the tools as the administrator saw them, and revokes them.
/// </summary>
public sealed class McpConnectionToolsTests
{
    private static readonly string _hash = new('a', 64);

    [Fact]
    public async Task Accept_ForgetsNothing_WhenTheServerDoesNotAnswer()
    {
        // Arrange: the page showed "search" as removed; when the administrator accepts, the server does not answer, so
        // every pinned tool looks removed.
        var connection = new McpConnection { ItemId = "c1" };
        var down = new McpServerCapabilities { IsHealthy = false, Tools = [] };
        var metadata = new Mock<IMcpServerMetadataCacheProvider>();
        metadata.Setup(provider => provider.GetCapabilitiesAsync(connection)).ReturnsAsync(down);
        var pins = new Mock<IMcpToolPinService>();
        pins.Setup(service => service.GetChanges(connection, down)).Returns(
        [
            new McpToolPinChange("search", McpToolPinState.Removed, null, null),
            new McpToolPinChange("delete", McpToolPinState.Removed, null, null),
        ]);
        var notifier = new Mock<INotifier>();

        var controller = CreateController(connection, pins.Object, allowed: true, metadata.Object, notifier.Object);

        // Act
        await controller.IndexPost("c1", new McpConnectionToolsOptions { BulkAction = McpConnectionToolsAction.Accept }, [":search", _hash + ":delete"]);

        // Assert: the removed tool keeps its pin; the tool posted with a hash keeps the version the page showed.
        pins.Verify(service => service.AcceptChangesAsync(
            connection,
            It.Is<IEnumerable<McpToolPinChange>>(changes => changes.Single().Name == "delete" && changes.Single().Hash == _hash),
            It.IsAny<CancellationToken>()), Times.Once);
        notifier.Verify(n => n.AddAsync(NotifyType.Warning, It.IsAny<LocalizedHtmlString>()), Times.Once);
    }

    [Fact]
    public async Task Index_ShowsTheAcceptedToolsAsUnknown_WhenTheServerDoesNotAnswer()
    {
        // Arrange
        var connection = new McpConnection { ItemId = "c1" };
        var down = new McpServerCapabilities { IsHealthy = false, Tools = [] };
        var metadata = new Mock<IMcpServerMetadataCacheProvider>();
        metadata.Setup(provider => provider.GetCapabilitiesAsync(connection)).ReturnsAsync(down);
        var pins = new Mock<IMcpToolPinService>();
        pins.Setup(service => service.GetChanges(connection, down)).Returns([new McpToolPinChange("search", McpToolPinState.Removed, null, null)]);

        var controller = CreateController(connection, pins.Object, allowed: true, metadata.Object);

        // Act
        var model = Assert.IsType<McpConnectionToolsViewModel>(Assert.IsType<ViewResult>(await controller.Index("c1")).Model);

        // Assert
        Assert.False(model.IsHealthy);
        Assert.Equal(0, model.PendingCount);
        Assert.True(Assert.Single(Assert.IsType<AdminListContext<McpToolReviewItem>>(model.List).Source).IsUnknown);
    }

    [Fact]
    public async Task Accept_IgnoresToolsTheServerDoesNotListNow()
    {
        // Arrange
        var connection = new McpConnection { ItemId = "c1" };
        var pins = CreateListingPins(connection, out var metadata, "search");

        var controller = CreateController(connection, pins.Object, allowed: true, metadata.Object);

        // Act
        await controller.IndexPost("c1", new McpConnectionToolsOptions { BulkAction = McpConnectionToolsAction.Accept }, [_hash + ":invented"]);

        // Assert
        pins.Verify(service => service.AcceptChangesAsync(It.IsAny<McpConnection>(), It.IsAny<IEnumerable<McpToolPinChange>>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Revoke_IgnoresToolsThatAreNotPinned()
    {
        // Arrange
        var connection = new McpConnection { ItemId = "c1" };
        connection.Put(new McpConnectionToolPins { Tools = new Dictionary<string, string>(StringComparer.Ordinal) { ["search"] = _hash } });
        var pins = CreatePinnedPins(connection, "search");

        var controller = CreateController(connection, pins.Object, allowed: true);

        // Act
        await controller.IndexPost("c1", new McpConnectionToolsOptions { BulkAction = McpConnectionToolsAction.Revoke }, [_hash + ":search", _hash + ":invented"]);

        // Assert
        pins.Verify(service => service.RevokeToolsAsync(connection, It.Is<IEnumerable<string>>(names => names.Single() == "search"), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Accept_PinsTheHashesTheAdministratorWasShown()
    {
        // Arrange
        var connection = new McpConnection { ItemId = "c1", DisplayText = "GitHub" };
        var pins = CreateListingPins(connection, out var metadata, "search");
        IEnumerable<McpToolPinChange> accepted = null;
        pins.Setup(service => service.AcceptChangesAsync(connection, It.IsAny<IEnumerable<McpToolPinChange>>(), It.IsAny<CancellationToken>()))
            .Callback((McpConnection _, IEnumerable<McpToolPinChange> changes, CancellationToken _) => accepted = changes.ToList())
            .Returns(Task.CompletedTask);

        var controller = CreateController(connection, pins.Object, allowed: true, metadata.Object);

        // Act
        var result = await controller.IndexPost("c1", new McpConnectionToolsOptions { BulkAction = McpConnectionToolsAction.Accept }, [_hash + ":search"]);

        // Assert
        Assert.IsType<RedirectToActionResult>(result);
        var change = Assert.Single(accepted);
        Assert.Equal("search", change.Name);
        Assert.Equal(_hash, change.Hash);
        pins.Verify(service => service.RevokeToolsAsync(It.IsAny<McpConnection>(), It.IsAny<IEnumerable<string>>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Revoke_RemovesThePinsOfTheSelectedTools()
    {
        // Arrange
        var connection = new McpConnection { ItemId = "c1" };
        connection.Put(new McpConnectionToolPins { Tools = new Dictionary<string, string>(StringComparer.Ordinal) { ["search"] = _hash } });
        var pins = CreatePinnedPins(connection, "search");

        var controller = CreateController(connection, pins.Object, allowed: true);

        // Act
        await controller.IndexPost("c1", new McpConnectionToolsOptions { BulkAction = McpConnectionToolsAction.Revoke }, [_hash + ":search"]);

        // Assert
        pins.Verify(service => service.RevokeToolsAsync(connection, It.Is<IEnumerable<string>>(names => names.Single() == "search"), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Revoke_RemovesAToolOfTheFirstListingKeptInMemory_WhenNoPinsAreStored()
    {
        // Arrange: the connection has no stored pins; the pin service decides with its first listing kept in memory.
        var connection = new McpConnection { ItemId = "c1" };
        var pins = CreatePinnedPins(connection, "search");

        var controller = CreateController(connection, pins.Object, allowed: true);

        // Act
        await controller.IndexPost("c1", new McpConnectionToolsOptions { BulkAction = McpConnectionToolsAction.Revoke }, [_hash + ":search"]);

        // Assert
        pins.Verify(service => service.RevokeToolsAsync(connection, It.Is<IEnumerable<string>>(names => names.Single() == "search"), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Accept_StoresTheToolsOfAConnectionWhoseFirstListingIsKeptInMemory()
    {
        // Arrange: "search" is kept in memory as accepted, and the server lists "delete" too.
        var connection = new McpConnection { ItemId = "c1" };
        var capabilities = new McpServerCapabilities { IsHealthy = true, Tools = [new McpServerCapability { Name = "search" }, new McpServerCapability { Name = "delete" }] };
        var metadata = new Mock<IMcpServerMetadataCacheProvider>();
        metadata.Setup(provider => provider.GetCapabilitiesAsync(connection)).ReturnsAsync(capabilities);
        var pins = new Mock<IMcpToolPinService>();
        pins.Setup(service => service.GetChanges(connection, capabilities)).Returns(
        [
            new McpToolPinChange("search", McpToolPinState.Accepted, capabilities.Tools[0], _hash),
            new McpToolPinChange("delete", McpToolPinState.New, capabilities.Tools[1], _hash),
        ]);

        var controller = CreateController(connection, pins.Object, allowed: true, metadata.Object);

        // Act
        await controller.IndexPost("c1", new McpConnectionToolsOptions { BulkAction = McpConnectionToolsAction.Accept }, [_hash + ":delete"]);

        // Assert: accepting goes through the pin service, which stores the pins.
        pins.Verify(service => service.AcceptChangesAsync(connection, It.Is<IEnumerable<McpToolPinChange>>(changes => changes.Single().Name == "delete"), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task APersonWhoCannotManageConnections_IsForbidden()
    {
        // Arrange
        var pins = new Mock<IMcpToolPinService>();
        var controller = CreateController(new McpConnection { ItemId = "c1" }, pins.Object, allowed: false);

        // Act
        var result = await controller.IndexPost("c1", new McpConnectionToolsOptions { BulkAction = McpConnectionToolsAction.Accept }, [_hash + ":search"]);

        // Assert
        Assert.IsType<ForbidResult>(result);
        pins.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task Index_ListsWhatTheServerListsNow_AgainstTheAcceptedTools()
    {
        // Arrange
        var connection = new McpConnection { ItemId = "c1", DisplayText = "GitHub" };
        connection.Put(new McpConnectionToolPins { AcceptedUtc = new DateTime(2026, 12, 1, 12, 0, 0, DateTimeKind.Utc) });
        var capabilities = new McpServerCapabilities { IsHealthy = true, Tools = [new McpServerCapability { Name = "search" }] };
        var metadata = new Mock<IMcpServerMetadataCacheProvider>();
        metadata.Setup(provider => provider.GetCapabilitiesAsync(connection)).ReturnsAsync(capabilities);
        var pins = new Mock<IMcpToolPinService>();
        pins.Setup(service => service.GetChanges(connection, capabilities)).Returns(
        [
            new McpToolPinChange("search", McpToolPinState.Accepted, capabilities.Tools[0], _hash),
            new McpToolPinChange("delete", McpToolPinState.New, new McpServerCapability { Name = "delete" }, _hash),
        ]);

        var controller = CreateController(connection, pins.Object, allowed: true, metadata.Object);

        // Act
        var result = Assert.IsType<ViewResult>(await controller.Index("c1"));

        // Assert
        var model = Assert.IsType<McpConnectionToolsViewModel>(result.Model);
        Assert.Equal(1, model.PendingCount);
        Assert.True(model.IsHealthy);
        Assert.NotNull(model.AcceptedLocal);
        metadata.Verify(provider => provider.InvalidateAsync("c1"), Times.Once);
    }

    // The pin service compares the pins with no listing for a revoke: every pinned tool shows as removed.
    private static Mock<IMcpToolPinService> CreatePinnedPins(McpConnection connection, params string[] pinned)
    {
        var pins = new Mock<IMcpToolPinService>();
        pins.Setup(service => service.GetChanges(connection, null))
            .Returns([.. pinned.Select(name => new McpToolPinChange(name, McpToolPinState.Removed, null, null))]);

        return pins;
    }

    private static Mock<IMcpToolPinService> CreateListingPins(McpConnection connection, out Mock<IMcpServerMetadataCacheProvider> metadata, params string[] listed)
    {
        var capabilities = new McpServerCapabilities { IsHealthy = true, Tools = [.. listed.Select(name => new McpServerCapability { Name = name })] };
        metadata = new Mock<IMcpServerMetadataCacheProvider>();
        metadata.Setup(provider => provider.GetCapabilitiesAsync(connection)).ReturnsAsync(capabilities);

        var pins = new Mock<IMcpToolPinService>();
        pins.Setup(service => service.GetChanges(connection, capabilities))
            .Returns([.. capabilities.Tools.Select(tool => new McpToolPinChange(tool.Name, McpToolPinState.New, tool, _hash))]);

        return pins;
    }

    private static McpConnectionToolsController CreateController(McpConnection connection, IMcpToolPinService pins, bool allowed, IMcpServerMetadataCacheProvider metadata = null, INotifier notifier = null)
    {
        var manager = new Mock<ISourceCatalogManager<McpConnection>>();
        manager.Setup(m => m.FindByIdAsync(connection.ItemId)).ReturnsAsync(connection);

        var authorization = new Mock<IAuthorizationService>();
        authorization
            .Setup(service => service.AuthorizeAsync(It.IsAny<ClaimsPrincipal>(), It.IsAny<object>(), It.IsAny<IEnumerable<IAuthorizationRequirement>>()))
            .ReturnsAsync(allowed ? AuthorizationResult.Success() : AuthorizationResult.Failed());

        var clock = new Mock<ILocalClock>();
        clock.Setup(c => c.ConvertToLocalAsync(It.IsAny<DateTimeOffset>())).ReturnsAsync((DateTimeOffset value) => value);

        var htmlLocalizer = new Mock<IHtmlLocalizer<McpConnectionToolsController>>();
        htmlLocalizer.Setup(l => l[It.IsAny<string>()]).Returns((string name) => new LocalizedHtmlString(name, name));
        htmlLocalizer.Setup(l => l[It.IsAny<string>(), It.IsAny<object[]>()]).Returns((string name, object[] _) => new LocalizedHtmlString(name, name));

        var stringLocalizer = new Mock<IStringLocalizer<McpConnectionToolsController>>();
        stringLocalizer.Setup(l => l[It.IsAny<string>()]).Returns((string name) => new LocalizedString(name, name));

        return new McpConnectionToolsController(
            manager.Object,
            metadata ?? Mock.Of<IMcpServerMetadataCacheProvider>(),
            pins,
            authorization.Object,
            clock.Object,
            notifier ?? Mock.Of<INotifier>(),
            htmlLocalizer.Object,
            stringLocalizer.Object)
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext { User = new ClaimsPrincipal(new ClaimsIdentity("test")) } },
        };
    }
}
