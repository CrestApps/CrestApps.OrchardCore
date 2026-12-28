using CrestApps.Core.AI.Documents;
using CrestApps.Core.AI.Models;
using CrestApps.OrchardCore.AI.Core;
using CrestApps.OrchardCore.Tests.Modules.AI.Chat.Interactions;
using Microsoft.AspNetCore.Authorization;

namespace CrestApps.OrchardCore.Tests.Modules.AI.Documents;

/// <summary>
/// Whoever may edit a chat interaction may add, remove and download its files, with "Edit own chat interactions" for
/// their own one too.
/// </summary>
public sealed class OrchardChatInteractionDocumentAuthorizationHandlerTests
{
    public static TheoryData<string, string, bool> Cases => new()
    {
        { nameof(AIPermissions.EditOwnChatInteractions), "user-1", true },
        { nameof(AIPermissions.EditOwnChatInteractions), "user-2", false },
        { nameof(AIPermissions.EditChatInteractions), "user-1", true },
        { nameof(AIPermissions.EditChatInteractions), "user-2", true },
        { nameof(AIPermissions.ListChatInteractions), "user-1", false },
    };

    [Theory]
    [MemberData(nameof(Cases))]
    public async Task ManageDocuments_FollowsTheEditPermissionOnTheInteraction(string permissionName, string ownerId, bool expected)
    {
        // Arrange
        var permission = permissionName switch
        {
            nameof(AIPermissions.EditOwnChatInteractions) => AIPermissions.EditOwnChatInteractions,
            nameof(AIPermissions.EditChatInteractions) => AIPermissions.EditChatInteractions,
            _ => AIPermissions.ListChatInteractions,
        };
        var user = ChatInteractionTestAuthorization.CreateUser("user-1", permission);
        var interaction = new ChatInteraction { ItemId = "interaction-1", OwnerId = ownerId };

        // Act
        var result = await ChatInteractionTestAuthorization.CreateService()
            .AuthorizeAsync(user, interaction, [AIChatDocumentOperations.ManageDocuments]);

        // Assert
        Assert.Equal(expected, result.Succeeded);
    }
}
