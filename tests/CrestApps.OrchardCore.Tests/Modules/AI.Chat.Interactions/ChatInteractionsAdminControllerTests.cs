using System.Text.Json.Nodes;
using CrestApps.Core.AI.Models;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.AI.Chat.Interactions.Controllers;
using CrestApps.OrchardCore.AI.Chat.Interactions.ViewModels;
using CrestApps.OrchardCore.AI.Core;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Localization;
using Microsoft.Extensions.Localization;
using Moq;
using OrchardCore.DisplayManagement;
using OrchardCore.DisplayManagement.ModelBinding;
using OrchardCore.DisplayManagement.Notify;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Tests.Modules.AI.Chat.Interactions;

/// <summary>
/// "Edit own chat interactions" lets a user start a chat interaction and open their own. The page once asked for "Edit
/// any chat interactions" before it looked at the interaction, so the "own" permission did nothing by itself.
/// </summary>
public sealed class ChatInteractionsAdminControllerTests
{
    private const string UserId = "user-1";
    private const string OwnInteractionId = "own-interaction";
    private const string OtherInteractionId = "other-interaction";

    [Fact]
    public async Task Chat_NewInteractionWithEditOwn_IsSavedAndOpened()
    {
        // Arrange
        var harness = new Harness(AIPermissions.EditOwnChatInteractions);

        // Act
        var result = await harness.Controller.Chat(null);

        // Assert
        Assert.IsType<EditChatInteractionEntryViewModel>(Assert.IsType<ViewResult>(result).Model);
        harness.VerifyCreated(Times.Once());
    }

    [Fact]
    public async Task Chat_OwnInteractionWithEditOwn_IsOpened()
    {
        // Arrange
        var harness = new Harness(AIPermissions.EditOwnChatInteractions);

        // Act
        var result = await harness.Controller.Chat(OwnInteractionId);

        // Assert
        var model = Assert.IsType<EditChatInteractionEntryViewModel>(Assert.IsType<ViewResult>(result).Model);
        Assert.Equal(OwnInteractionId, model.ItemId);
    }

    [Fact]
    public async Task Chat_InteractionOfAnotherUserWithEditOwn_IsForbidden()
    {
        // Arrange
        var harness = new Harness(AIPermissions.EditOwnChatInteractions);

        // Act
        var result = await harness.Controller.Chat(OtherInteractionId);

        // Assert
        Assert.IsType<ForbidResult>(result);
    }

    // The unknown ID gets the same answer as the others, so the page doesn't tell the user which interactions exist.
    [Theory]
    [InlineData(null)]
    [InlineData(OwnInteractionId)]
    [InlineData(OtherInteractionId)]
    [InlineData("unknown")]
    public async Task Chat_WithoutAnEditPermission_IsForbiddenAndSavesNothing(string itemId)
    {
        // Arrange
        var harness = new Harness(AIPermissions.ListChatInteractions);

        // Act
        var result = await harness.Controller.Chat(itemId);

        // Assert
        Assert.IsType<ForbidResult>(result);
        harness.VerifyCreated(Times.Never());
    }

    [Fact]
    public async Task Chat_NewInteractionWithEditAny_IsSavedAndOpened()
    {
        // Arrange
        var harness = new Harness(AIPermissions.EditChatInteractions);

        // Act
        var result = await harness.Controller.Chat(null);

        // Assert
        Assert.IsType<ViewResult>(result);
        harness.VerifyCreated(Times.Once());
    }

    [Fact]
    public async Task Chat_InteractionOfAnotherUserWithEditAny_IsOpened()
    {
        // Arrange
        var harness = new Harness(AIPermissions.EditChatInteractions);

        // Act
        var result = await harness.Controller.Chat(OtherInteractionId);

        // Assert
        var model = Assert.IsType<EditChatInteractionEntryViewModel>(Assert.IsType<ViewResult>(result).Model);
        Assert.Equal(OtherInteractionId, model.ItemId);
    }

    private sealed class Harness
    {
        private readonly Mock<ICatalogManager<ChatInteraction>> _interactionManager = new();

        public Harness(params Permission[] permissions)
        {
            _interactionManager
                .Setup(manager => manager.FindByIdAsync(OwnInteractionId, It.IsAny<CancellationToken>()))
                .ReturnsAsync(new ChatInteraction { ItemId = OwnInteractionId, OwnerId = UserId });
            _interactionManager
                .Setup(manager => manager.FindByIdAsync(OtherInteractionId, It.IsAny<CancellationToken>()))
                .ReturnsAsync(new ChatInteraction { ItemId = OtherInteractionId, OwnerId = "user-2" });

            // CrestApps.Core makes the current user the owner before the new interaction is returned.
            _interactionManager
                .Setup(manager => manager.NewAsync(It.IsAny<JsonNode>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(() => new ChatInteraction { ItemId = "new-interaction", OwnerId = UserId });

            Controller = new AdminController(
                _interactionManager.Object,
                ChatInteractionTestAuthorization.CreateService(),
                Mock.Of<IDisplayManager<ChatInteraction>>(),
                Mock.Of<IUpdateModelAccessor>(),
                Mock.Of<INotifier>(),
                Mock.Of<IHtmlLocalizer<AdminController>>(),
                Mock.Of<IStringLocalizer<AdminController>>())
            {
                ControllerContext = new ControllerContext
                {
                    HttpContext = new DefaultHttpContext
                    {
                        User = ChatInteractionTestAuthorization.CreateUser(UserId, permissions),
                    },
                },
            };
        }

        public AdminController Controller { get; }

        public void VerifyCreated(Times times)
        {
            _interactionManager.Verify(manager => manager.CreateAsync(It.IsAny<ChatInteraction>(), It.IsAny<CancellationToken>()), times);
        }
    }
}
