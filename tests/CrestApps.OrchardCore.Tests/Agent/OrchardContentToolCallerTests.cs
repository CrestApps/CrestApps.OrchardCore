using System.Text.Json;
using CrestApps.OrchardCore.AI.Agent.ContentLocalization;
using CrestApps.OrchardCore.AI.Agent.Contents;
using CrestApps.OrchardCore.AI.Agent.ContentTypes;
using CrestApps.OrchardCore.AI.Agent.Flows;
using CrestApps.OrchardCore.AI.Agent.PublishLater;
using Microsoft.Extensions.AI;

namespace CrestApps.OrchardCore.Tests.Agent;

/// <summary>
/// The JSON schema of every Orchard Core content tool takes no argument it does not declare and describes each
/// argument. The tools check no permission: their behavior for any caller is covered by the tests of each tool.
/// </summary>
public sealed class OrchardContentToolCallerTests
{
    public static TheoryData<string> ToolNames =>
    [
        GetContentItemTool.TheName,
        ListContentItemsTool.TheName,
        ListContentItemVersionsTool.TheName,
        CompareContentItemVersionsTool.TheName,
        RestoreContentItemVersionTool.TheName,
        DiscardContentItemDraftTool.TheName,
        ChangeContentItemOwnerTool.TheName,
        SaveContentTypePartTool.TheName,
        RemoveContentTypePartTool.TheName,
        SaveContentPartFieldTool.TheName,
        RemoveContentPartFieldTool.TheName,
        ListShapeAlternatesTool.TheName,
        LocalizeContentItemTool.TheName,
        SaveNestedContentItemTool.TheName,
        RemoveNestedContentItemTool.TheName,
        ScheduleContentItemTool.TheName,
    ];

    [Theory]
    [MemberData(nameof(ToolNames))]
    public void JsonSchema_ClosesTheArgumentsAndDescribesEachOne(string toolName)
    {
        // Arrange
        var (tool, _) = CreateTool(toolName);

        // Act
        var schema = tool.JsonSchema;

        // Assert
        Assert.Equal(toolName, tool.Name);
        Assert.False(string.IsNullOrWhiteSpace(tool.Description));
        Assert.Equal(JsonValueKind.False, schema.GetProperty("additionalProperties").ValueKind);
        Assert.Equal(JsonValueKind.Array, schema.GetProperty("required").ValueKind);

        var properties = schema.GetProperty("properties").EnumerateObject().ToList();

        Assert.All(properties, property => Assert.False(string.IsNullOrWhiteSpace(property.Value.GetProperty("description").GetString())));
        Assert.All(schema.GetProperty("required").EnumerateArray(), required => Assert.Contains(properties, property => property.Name == required.GetString()));
    }

    private static (AIFunction Tool, Dictionary<string, object> Arguments) CreateTool(string toolName)
    {
        var item = new Dictionary<string, object> { ["contentItemId"] = "item-1" };

        return toolName switch
        {
            GetContentItemTool.TheName => (new GetContentItemTool(), new() { ["contentItemId"] = "item-1", ["include"] = new[] { "localizations", "nested" } }),
            ListContentItemsTool.TheName => (new ListContentItemsTool(), []),
            ListContentItemVersionsTool.TheName => (new ListContentItemVersionsTool(), item),
            CompareContentItemVersionsTool.TheName => (new CompareContentItemVersionsTool(), item),
            RestoreContentItemVersionTool.TheName => (new RestoreContentItemVersionTool(), new() { ["contentItemVersionId"] = "version-1" }),
            DiscardContentItemDraftTool.TheName => (new DiscardContentItemDraftTool(), item),
            ChangeContentItemOwnerTool.TheName => (new ChangeContentItemOwnerTool(), new() { ["contentItemId"] = "item-1", ["userName"] = "jane" }),
            SaveContentTypePartTool.TheName => (new SaveContentTypePartTool(), new() { ["contentType"] = "Page", ["part"] = "TitlePart" }),
            RemoveContentTypePartTool.TheName => (new RemoveContentTypePartTool(), new() { ["contentType"] = "Page", ["name"] = "TitlePart" }),
            SaveContentPartFieldTool.TheName => (new SaveContentPartFieldTool(), new() { ["part"] = "Page", ["displayName"] = "Subtitle", ["fieldType"] = "TextField" }),
            RemoveContentPartFieldTool.TheName => (new RemoveContentPartFieldTool(), new() { ["part"] = "Page", ["name"] = "Subtitle" }),
            ListShapeAlternatesTool.TheName => (new ListShapeAlternatesTool(), new() { ["contentType"] = "Page" }),
            LocalizeContentItemTool.TheName => (new LocalizeContentItemTool(), new() { ["contentItemId"] = "item-1", ["targetCulture"] = "fr" }),
            SaveNestedContentItemTool.TheName => (new SaveNestedContentItemTool(), new() { ["contentItemId"] = "item-1", ["nestedContentItemId"] = "nested-1", ["afterId"] = string.Empty }),
            RemoveNestedContentItemTool.TheName => (new RemoveNestedContentItemTool(), new() { ["contentItemId"] = "item-1", ["nestedContentItemId"] = "nested-1" }),
            ScheduleContentItemTool.TheName => (new ScheduleContentItemTool(), new() { ["contentItemId"] = "item-1", ["action"] = "publish", ["when"] = "2999-01-01T08:00" }),
            _ => throw new ArgumentOutOfRangeException(nameof(toolName), toolName, "The tool has no test arguments."),
        };
    }
}
