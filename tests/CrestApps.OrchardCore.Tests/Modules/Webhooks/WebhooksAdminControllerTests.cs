using CrestApps.OrchardCore.Tests.Agent.AIModels;
using CrestApps.OrchardCore.Tests.Doubles;
using CrestApps.OrchardCore.Tests.Modules.Webhooks.AI;
using CrestApps.OrchardCore.Webhooks;
using CrestApps.OrchardCore.Webhooks.Controllers;
using CrestApps.OrchardCore.Webhooks.Core.Models;
using CrestApps.OrchardCore.Webhooks.Core.Services;
using CrestApps.OrchardCore.Webhooks.Services;
using CrestApps.OrchardCore.Webhooks.ViewModels;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using OrchardCore.DisplayManagement;
using OrchardCore.DisplayManagement.ModelBinding;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Tests.Modules.Webhooks;

/// <summary>
/// Configuration › Webhooks adds or saves a webhook only when its form is valid: no name, an address events may not be
/// posted to, a field that did not bind or an editor card that refuses the post shows the form again, adds nothing and
/// leaves the webhook as it was; and only someone who manages webhooks deletes one. These tests pin the order the page
/// checks and saves in, as it was before its code moved to <see cref="WebhookSubscriptionCommands"/>.
/// </summary>
public sealed class WebhooksAdminControllerTests
{
    private readonly WebhookToolHarness _harness = new();
    private readonly Mock<IDisplayManager<WebhookEditViewModel>> _editor = new();
    private readonly RecordingNotifier _notifier = new();

    /// <summary>
    /// A new webhook without a name is shown again with the error, and not added.
    /// </summary>
    [Fact]
    public async Task CreatePost_WithoutAName_ShowsTheFormAgain_AndAddsNoWebhook()
    {
        // Arrange
        var controller = CreateController(WebhookPermissions.ManageWebhooks);

        // Act
        var result = await controller.CreatePost(new WebhookEditViewModel { Name = "  ", Url = "https://erp.example.com/hooks", Events = ["order.paid"] });

        // Assert
        Assert.Equal("Edit", Assert.IsType<ViewResult>(result).ViewName);
        Assert.True(controller.ModelState.ContainsKey(nameof(WebhookEditViewModel.Name)));
        Assert.Empty(_harness.Subscriptions);
    }

    /// <summary>
    /// A new webhook whose form had a field that did not bind is shown again, and not added.
    /// </summary>
    [Fact]
    public async Task CreatePost_WhenAFieldDidNotBind_ShowsTheFormAgain_AndAddsNoWebhook()
    {
        // Arrange
        var controller = CreateController(WebhookPermissions.ManageWebhooks);
        controller.ModelState.AddModelError(nameof(WebhookEditViewModel.IsEnabled), "The value 'maybe' is not valid.");

        // Act
        var result = await controller.CreatePost(new WebhookEditViewModel { Name = "ERP", Url = "https://erp.example.com/hooks", Events = ["order.paid"] });

        // Assert
        Assert.Equal("Edit", Assert.IsType<ViewResult>(result).ViewName);
        Assert.Empty(_harness.Subscriptions);
    }

    /// <summary>
    /// A valid new webhook is added once.
    /// </summary>
    [Fact]
    public async Task CreatePost_WhenTheFormIsValid_AddsTheWebhookOnce()
    {
        // Arrange
        var controller = CreateController(WebhookPermissions.ManageWebhooks);

        // Act
        var result = await controller.CreatePost(new WebhookEditViewModel { Name = "ERP", Url = "https://erp.example.com/hooks", Events = ["order.paid"] });

        // Assert
        Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal("ERP", Assert.Single(_harness.Subscriptions).Value.Name);
    }

    /// <summary>
    /// An edit to an address events may not be posted to is shown again with the error, and the webhook keeps its name,
    /// address and events.
    /// </summary>
    [Fact]
    public async Task EditPost_ToAnAddressThatIsNotAllowed_ShowsTheFormAgain_AndKeepsTheWebhook()
    {
        // Arrange
        var webhook = _harness.AddWebhook();
        var controller = CreateController(WebhookPermissions.ManageWebhooks);

        // Act
        var result = await controller.EditPost("w1", new WebhookEditViewModel { Name = "Billing", Url = "http://billing.example.com/hooks", AllEvents = true });

        // Assert
        Assert.IsType<ViewResult>(result);
        Assert.True(controller.ModelState.ContainsKey(nameof(WebhookEditViewModel.Url)));
        AssertUnchanged(webhook);
    }

    /// <summary>
    /// An edit whose editor card, added by another module, refuses the post is shown again, and the webhook keeps what it
    /// had: what was typed is not copied onto it before the card's error is known.
    /// </summary>
    [Fact]
    public async Task EditPost_WhenAnEditorCardRefuses_ShowsTheFormAgain_AndKeepsTheWebhook()
    {
        // Arrange
        var webhook = _harness.AddWebhook();
        var controller = CreateController(WebhookPermissions.ManageWebhooks);
        _editor
            .Setup(manager => manager.UpdateEditorAsync(It.IsAny<WebhookEditViewModel>(), It.IsAny<IUpdateModel>(), It.IsAny<bool>(), It.IsAny<string>(), It.IsAny<string>()))
            .Callback(() => controller.ModelState.AddModelError("Filter.Note", RefusingSectionDisplayDriver<WebhookEditViewModel>.Error))
            .ReturnsAsync(Mock.Of<IShape>());

        // Act
        var result = await controller.EditPost("w1", new WebhookEditViewModel { Name = "Billing", Url = "https://billing.example.com/hooks", AllEvents = true });

        // Assert
        Assert.IsType<ViewResult>(result);
        Assert.True(controller.ModelState.ContainsKey("Filter.Note"));
        AssertUnchanged(webhook);
    }

    /// <summary>
    /// Someone without the webhooks permission can't delete a webhook, and its delivery log stays with it.
    /// </summary>
    [Fact]
    public async Task Delete_WithoutManageWebhooks_IsForbidden_AndDeletesNothing()
    {
        // Arrange
        _harness.AddWebhook();
        _harness.AddDelivery("d1", "w1", WebhookDeliveryStatus.Delivered);
        var controller = CreateController();

        // Act
        var result = await controller.Delete("w1");

        // Assert
        Assert.IsType<ForbidResult>(result);
        Assert.True(_harness.Subscriptions.ContainsKey("w1"));
        Assert.True(_harness.Deliveries.ContainsKey("d1"));
    }

    private static void AssertUnchanged(WebhookSubscription webhook)
    {
        Assert.Equal("ERP", webhook.Name);
        Assert.Equal("https://erp.example.com/hooks", webhook.Url);
        Assert.Equal(["order.paid"], webhook.Events);
        Assert.Equal(WebhookToolHarness.Now.AddDays(-1), webhook.ModifiedUtc);
    }

    private WebhooksAdminController CreateController(params Permission[] grants)
    {
        var services = _harness.Build();

        return new WebhooksAdminController(
            services.GetRequiredService<IWebhookSubscriptionStore>(),
            services.GetRequiredService<IWebhookDeliveryStore>(),
            _harness.Dispatcher,
            services.GetRequiredService<IWebhookEventCatalog>(),
            services.GetRequiredService<WebhookSubscriptionCommands>(),
            TestSecurity.Granting(grants),
            _notifier,
            _editor.Object,
            Mock.Of<IUpdateModelAccessor>(),
            new EchoHtmlLocalizer<WebhooksAdminController>(),
            new PassThroughStringLocalizer<WebhooksAdminController>())
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext { User = TestSecurity.User("admin") } },
        };
    }
}
