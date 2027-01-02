using System.Security.Claims;
using CrestApps.OrchardCore.Omnichannel.Core.Models;
using CrestApps.OrchardCore.Omnichannel.Core.Services;
using CrestApps.OrchardCore.Omnichannel.Messaging.Controllers;
using CrestApps.OrchardCore.Omnichannel.Messaging.Core;
using CrestApps.OrchardCore.Omnichannel.Messaging.Core.Models;
using CrestApps.OrchardCore.Omnichannel.Messaging.Core.Services;
using CrestApps.OrchardCore.Omnichannel.Messaging.Models;
using CrestApps.OrchardCore.Outreach;
using CrestApps.OrchardCore.Tests.Doubles;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Moq;
using OrchardCore.DisplayManagement.Notify;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Tests.Omnichannel.Messaging;

/// <summary>
/// Tests sending and deleting a broadcast that was kept as a draft.
/// </summary>
public sealed class BroadcastDraftsControllerTests
{
    private const string Id = "broadcast-1";

    private readonly Mock<IMessagingBroadcastManager> _broadcasts = new();
    private readonly Mock<IOutreachAudienceProvider> _audience = new();
    private readonly RecordingNotifier _notifier = new();

    [Fact]
    public async Task Send_ADraft_QueuesIt()
    {
        // Arrange
        var broadcast = CreateDraft();

        // Act
        var result = await SendAsync(broadcast);

        // Assert
        Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal(MessagingBroadcastStatus.Queued, broadcast.Status);
        Assert.Equal(NotifyType.Success, Assert.Single(_notifier.Entries).Type);
        _broadcasts.Verify(manager => manager.UpdateAsync(broadcast, null, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Theory]
    [InlineData(MessagingBroadcastStatus.Queued)]
    [InlineData(MessagingBroadcastStatus.Running)]
    [InlineData(MessagingBroadcastStatus.Completed)]
    public async Task Send_WhatIsNoDraftAnyMore_IsRefused(MessagingBroadcastStatus status)
    {
        // Arrange
        var broadcast = CreateDraft();
        broadcast.Status = status;

        // Act
        await SendAsync(broadcast);

        // Assert
        AssertRefused(broadcast, status);
    }

    [Theory]
    [InlineData(false, true)]
    [InlineData(true, false)]
    public async Task Send_ToAnAudienceThatCanNotBeSentTo_IsRefused(bool isPermitted, bool isAvailable)
    {
        // Arrange
        var broadcast = CreateDraft();

        // Act
        await SendAsync(broadcast, isPermitted, isAvailable);

        // Assert
        AssertRefused(broadcast, MessagingBroadcastStatus.Draft);
    }

    [Fact]
    public async Task Send_WithoutASendingAddress_IsRefused()
    {
        // Arrange
        var broadcast = CreateDraft();
        broadcast.ServiceAddress = "+15550000000";

        // Act
        await SendAsync(broadcast);

        // Assert
        AssertRefused(broadcast, MessagingBroadcastStatus.Draft);
    }

    [Fact]
    public async Task SendAndDelete_WithoutThePermission_AreForbidden()
    {
        // Arrange
        var broadcast = CreateDraft();
        Setup(broadcast);

        // Act
        var sent = await SendAsync(CreateController(), isPermitted: true, isAvailable: true);
        var deleted = await CreateController().Delete(Id);

        // Assert
        Assert.IsType<ForbidResult>(sent);
        Assert.IsType<ForbidResult>(deleted);
        Assert.Equal(MessagingBroadcastStatus.Draft, broadcast.Status);
        _broadcasts.Verify(manager => manager.DeleteAsync(It.IsAny<MessagingBroadcast>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Theory]
    [InlineData(MessagingBroadcastStatus.Draft, 1)]
    [InlineData(MessagingBroadcastStatus.Completed, 0)]
    public async Task Delete_RemovesOnlyADraft(MessagingBroadcastStatus status, int times)
    {
        // Arrange
        var broadcast = CreateDraft();
        broadcast.Status = status;
        Setup(broadcast);

        // Act
        await CreateController(MessagingPermissions.SendGroupMessages).Delete(Id);

        // Assert
        _broadcasts.Verify(manager => manager.DeleteAsync(broadcast, It.IsAny<CancellationToken>()), Times.Exactly(times));
    }

    private static MessagingBroadcast CreateDraft()
        => new()
        {
            ItemId = Id,
            Channel = "SMS",
            ServiceAddress = "+12125550199",
            Body = "We open at nine on Monday.",
            AudienceProvider = "Lists",
            AudienceId = "list-1",
        };

    private void AssertRefused(MessagingBroadcast broadcast, MessagingBroadcastStatus status)
    {
        Assert.Equal(status, broadcast.Status);
        Assert.Equal(NotifyType.Error, Assert.Single(_notifier.Entries).Type);
        _broadcasts.Verify(manager => manager.UpdateAsync(It.IsAny<MessagingBroadcast>(), null, It.IsAny<CancellationToken>()), Times.Never);
    }

    private void Setup(MessagingBroadcast broadcast)
        => _broadcasts.Setup(manager => manager.FindByIdAsync(Id, It.IsAny<CancellationToken>())).ReturnsAsync(broadcast);

    private Task<IActionResult> SendAsync(MessagingBroadcast broadcast, bool isPermitted = true, bool isAvailable = true)
    {
        Setup(broadcast);

        return SendAsync(CreateController(MessagingPermissions.SendGroupMessages), isPermitted, isAvailable);
    }

    private Task<IActionResult> SendAsync(BroadcastDraftsController controller, bool isPermitted, bool isAvailable)
    {
        var endpoints = new Mock<IOmnichannelChannelEndpointManager>();
        endpoints
            .Setup(manager => manager.GetByServiceAddressAsync("SMS", "+12125550199", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new OmnichannelChannelEndpoint { ItemId = "endpoint-1", Value = "+12125550199" });

        _audience.Setup(provider => provider.Name).Returns("Lists");
        _audience.Setup(provider => provider.Supports("SMS")).Returns(true);
        _audience.Setup(provider => provider.CanSendAsync(It.IsAny<ClaimsPrincipal>(), It.IsAny<CancellationToken>())).ReturnsAsync(isPermitted);
        _audience.Setup(provider => provider.FindAsync("list-1", It.IsAny<CancellationToken>())).ReturnsAsync(new OutreachAudienceOption("list-1", "Customers", isAvailable));

        return controller.Send(Id, endpoints.Object, channels: null, contacts: null, workspace: null, [_audience.Object], []);
    }

    private BroadcastDraftsController CreateController(params Permission[] permissions)
        => new(_broadcasts.Object, TestSecurity.Granting(permissions), _notifier, new EchoHtmlLocalizer<BroadcastDraftsController>())
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext { User = TestSecurity.User("ann") } },
        };
}
