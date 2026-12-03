using CrestApps.Core.AI.Models;
using CrestApps.OrchardCore.AI.Chat.Interactions.ViewModels;
using CrestApps.OrchardCore.AI.Chat.ViewModels;
using CrestApps.OrchardCore.AI.Core.ViewModels;

namespace CrestApps.OrchardCore.Tests.AI;

/// <summary>
/// A tool picker posts only the names of the ticked tools, so a form stays far below ASP.NET Core's limit of 1,024 form
/// values however many tools there are. A form that still posts every tool with whether it is ticked is read as before.
/// </summary>
public sealed class ToolPickerSelectionTests
{
    [Fact]
    public void PostedNames_AreTheTickedTools()
    {
        // Arrange
        var profileTools = new EditProfileToolsViewModel { SelectedToolNames = ["listUsers", "getUser"] };
        var interactionTools = new EditChatInteractionToolsViewModel { SelectedToolNames = ["listUsers"] };
        var postSession = new AIProfilePostSessionViewModel { SelectedPostSessionToolNames = ["sendEmail"] };

        // Act and Assert
        Assert.Equal(["listUsers", "getUser"], profileTools.GetSelectedToolNames());
        Assert.Equal(["listUsers"], interactionTools.GetSelectedToolNames());
        Assert.Equal(["sendEmail"], postSession.GetSelectedPostSessionToolNames());
    }

    [Fact]
    public void NothingTicked_IsNoTools()
    {
        // Arrange: an unticked checkbox posts nothing, so neither list is bound.
        var profileTools = new EditProfileToolsViewModel();
        var interactionTools = new EditChatInteractionToolsViewModel();
        var postSession = new AIProfilePostSessionViewModel();

        // Act and Assert
        Assert.Empty(profileTools.GetSelectedToolNames());
        Assert.Empty(interactionTools.GetSelectedToolNames());
        Assert.Empty(postSession.GetSelectedPostSessionToolNames());
    }

    [Fact]
    public void AFormThatPostsEveryTool_IsReadAsBefore()
    {
        // Arrange
        var profileTools = new EditProfileToolsViewModel
        {
            Tools = new Dictionary<string, ToolEntry[]>
            {
                ["Users"] =
                [
                    new ToolEntry { ItemId = "listUsers", IsSelected = true },
                    new ToolEntry { ItemId = "deleteUser", IsSelected = false },
                ],
                ["Empty"] = null,
            },
        };
        var postSession = new AIProfilePostSessionViewModel
        {
            PostSessionTools = new Dictionary<string, PostSessionToolEntry[]>
            {
                ["Communications"] =
                [
                    new PostSessionToolEntry { ItemId = "sendEmail", IsSelected = true },
                    new PostSessionToolEntry { ItemId = "sendSmsMessage", IsSelected = false },
                ],
            },
        };

        // Act and Assert
        Assert.Equal(["listUsers"], profileTools.GetSelectedToolNames());
        Assert.Equal(["sendEmail"], postSession.GetSelectedPostSessionToolNames());
    }
}
