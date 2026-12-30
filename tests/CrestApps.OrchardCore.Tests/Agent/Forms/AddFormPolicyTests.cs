using CrestApps.OrchardCore.AI.Agent.Forms;
using CrestApps.OrchardCore.Tests.Agent.ContentTypes;
using CrestApps.OrchardCore.Tests.AI.Access;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Metadata.Settings;

namespace CrestApps.OrchardCore.Tests.Agent.Forms;

/// <summary>
/// A form changes a page, starts a workflow that is live at once and makes a content type, so adding one takes the
/// permissions for all three.
/// </summary>
public sealed class AddFormPolicyTests
{
    [Theory]
    [InlineData(null, true, true)]
    [InlineData("EditContent", true, false)]
    [InlineData("ManageWorkflows", true, false)]
    [InlineData("EditContentTypes", true, false)]
    [InlineData("PublishContent", true, true)]
    [InlineData("PublishContent", false, false)]
    public async Task EachPermission_IsNeeded(string missing, bool isDraft, bool expected)
    {
        // Act & Assert
        Assert.Equal(expected, await DecideAsync((permission, _) => permission != missing, isDraft));
    }

    [Fact]
    public async Task AWidgetTypeWithPermissionsOfItsOwn_IsCheckedToo()
    {
        // Act & Assert
        Assert.False(await DecideAsync((permission, contentType) => !(permission == "EditContent" && contentType == AddFormToContentItemTool.WidgetTypes[0]), isDraft: true));
    }

    private static async Task<bool> DecideAsync(Func<string, string, bool> isGranted, bool isDraft)
    {
        var store = new ContentDefinitionTestStore();

        store.AddType("Page");

        foreach (var widgetType in AddFormToContentItemTool.WidgetTypes)
        {
            store.AddType(widgetType, type => type.Securable());
        }

        var contentManager = new Mock<IContentManager>();
        contentManager
            .Setup(manager => manager.GetAsync("page-1", VersionOptions.Latest))
            .ReturnsAsync(new ContentItem { ContentItemId = "page-1", ContentType = "Page", Owner = "other" });

        using var services = AgentToolTestContext.CreateServices(authorize: (permission, resource) => isGranted(permission.Name, (resource as ContentItem)?.ContentType))
            .AddSingleton(contentManager.Object)
            .AddSingleton(store.Manager.Object)
            .BuildServiceProvider();

        var decision = await AIToolAccessTestServices.DecideAsync(AddFormToContentItemTool.TheName, services, new()
        {
            ["contentItemId"] = "page-1",
            ["isDraft"] = isDraft,
        });

        return decision.IsAllowed;
    }
}
