using System.Text.Json.Nodes;
using CrestApps.OrchardCore.AI.Agent.ContentTypes;
using Moq;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Metadata.Settings;

namespace CrestApps.OrchardCore.Tests.Agent.ContentTypes;

/// <summary>
/// The tool that makes a content type with its parts and fields in one call.
/// </summary>
public sealed class SaveContentTypeToolTests
{
    private readonly ContentDefinitionTestStore _store = new();

    public SaveContentTypeToolTests()
    {
        _store.AddPart("TitlePart", part => part.Attachable());
        _store.AddPart("AutoroutePart", part => part.Attachable());
        _store.Service
            .Setup(service => service.AddTypeAsync(It.IsAny<string>(), It.IsAny<string>()))
            .ReturnsAsync((string name, string displayName) => _store.AddType(name, type => type.WithDisplayName(displayName)));
    }

    [Fact]
    public async Task ANewType_GetsItsPartsAndFields()
    {
        // Act
        var json = AgentToolTestContext.ReadJson(await RunAsync(new()
        {
            ["name"] = "Drink",
            ["displayName"] = "Drink",
            ["parts"] = JsonNode.Parse("""["TitlePart", { "part": "AutoroutePart", "settings": { "AutoroutePartSettings": { "AllowCustomPath": true } } }]"""),
            ["fields"] = JsonNode.Parse("""[{ "name": "Price", "fieldType": "NumericField" }]"""),
        }));

        // Assert
        Assert.True(json.GetProperty("created").GetBoolean());
        Assert.False(json.TryGetProperty("problems", out _));

        var type = _store.TypeNamed("Drink");

        Assert.Contains(type.Parts, part => part.Name == "TitlePart");
        Assert.True(type.Parts.Single(part => part.Name == "AutoroutePart").Settings["AutoroutePartSettings"]["AllowCustomPath"].GetValue<bool>());
        Assert.Equal("Price", Assert.Single(_store.PartNamed("Drink").Fields).Name);
        Assert.Contains("Price", Assert.Single(json.GetProperty("notes").EnumerateArray()).GetString(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("Drink", null, """["TitlePart"]""", "Give a displayName")]
    [InlineData("Drink", "Drink", """["FlowPart"]""", "no content part named FlowPart")]
    [InlineData("Drink", "Drink", """[{ "name": "TitlePart" }]""", "parts must be a list of objects with a part")]
    [InlineData("My drink", "Drink", null, "Nothing was changed")]
    [InlineData("TitlePart", "Title", null, "already named 'TitlePart'")]
    public async Task AMistake_IsFoundBeforeAnythingIsSaved(string name, string displayName, string parts, string expected)
    {
        // Act
        var result = await RunAsync(new()
        {
            ["name"] = name,
            ["displayName"] = displayName,
            ["parts"] = parts is null ? null : JsonNode.Parse(parts),
        });

        // Assert
        Assert.StartsWith("Nothing was changed", result, StringComparison.Ordinal);
        Assert.Contains(expected, result, StringComparison.Ordinal);
        _store.Service.Verify(service => service.AddTypeAsync(It.IsAny<string>(), It.IsAny<string>()), Times.Never);
    }

    [Fact]
    public async Task AFieldThatFails_IsAProblem_AndTheRestIsSaved()
    {
        // Act
        var json = AgentToolTestContext.ReadJson(await RunAsync(new()
        {
            ["name"] = "Drink",
            ["displayName"] = "Drink",
            ["fields"] = JsonNode.Parse("""[{ "name": "Photo", "fieldType": "MediaField" }, { "name": "Price", "fieldType": "NumericField" }]"""),
        }));

        // Assert
        Assert.StartsWith("Photo:", Assert.Single(json.GetProperty("problems").EnumerateArray()).GetString(), StringComparison.Ordinal);
        Assert.Equal("Price", Assert.Single(_store.PartNamed("Drink").Fields).Name);
    }

    [Fact]
    public async Task AnExistingType_KeepsWhatIsLeftOut()
    {
        // Arrange
        _store.AddType("Drink", type => type.WithDisplayName("Drink").WithDescription("What we pour.").Creatable().WithPart("TitlePart", _store.PartNamed("TitlePart"), _ => { }));

        // Act
        var json = AgentToolTestContext.ReadJson(await RunAsync(new()
        {
            ["name"] = "Drink",
            ["parts"] = JsonNode.Parse("""["TitlePart", "AutoroutePart"]"""),
            ["listable"] = true,
        }));

        // Assert
        var type = _store.TypeNamed("Drink");
        var settings = type.GetSettings<ContentTypeSettings>();

        Assert.False(json.GetProperty("created").GetBoolean());
        Assert.False(json.TryGetProperty("problems", out _));
        Assert.True(settings.Creatable);
        Assert.True(settings.Listable);
        Assert.Equal("What we pour.", settings.Description);
        Assert.Equal(["TitlePart", "AutoroutePart"], type.Parts.Select(part => part.Name));
    }

    private async Task<string> RunAsync(Dictionary<string, object> arguments)
    {
        using var services = _store.BuildServices(new NumericField());

        return await AgentToolTestContext.InvokeAsync(new SaveContentTypeTool(), services, arguments);
    }

    private sealed class NumericField : ContentField
    {
    }
}
