using CrestApps.OrchardCore.ThemeDesigner;
using CrestApps.OrchardCore.ThemeDesigner.Models;
using Microsoft.Extensions.FileProviders;

namespace CrestApps.OrchardCore.Tests.ThemeDesigner;

public sealed class StarterDesignFolderProviderTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("designs").FullName;

    [Fact]
    public async Task GetDesigns_TakesWhatIsShared_UnlessTheDesignHasItsOwn()
    {
        // Arrange
        Write("Shared/design.json", """{ "parameters": [{ "name": "accent", "type": "Color", "default": "#000000" }, { "name": "note", "type": "Text" }] }""");
        Write("Shared/Layout.liquid", "shared [[note]]");
        Write("Shared/Menu.liquid", "menu");
        Write("Shared/base.css", "a { color: [[accent]]; }");
        Write("Harbor/design.json", """{ "name": "harbor", "displayName": "Harbor", "parameters": [{ "name": "accent", "type": "Color", "default": "#123456" }] }""");
        Write("Harbor/Layout.liquid", "own");
        Write("Harbor/design.css", "b { color: [[accent]]; }");

        // Act
        var design = Assert.Single(await ReadAsync());

        // Assert
        Assert.Equal("own", design.Templates["Layout"].Trim());
        Assert.Equal("menu", design.Templates["Menu"].Trim());
        Assert.Equal(["accent", "note"], design.Parameters.Select(parameter => parameter.Name));
        Assert.Equal("#123456", design.Parameters[0].Default);
        Assert.Equal("a { color: [[accent]]; }\n\nb { color: [[accent]]; }\n", design.Stylesheets["site-design"]);
    }

    // One bad folder must not take the page with the profiles down, nor the designs next to it.
    [Theory]
    [InlineData("design.json", "{ not json")]
    [InlineData("Layout.liquid", "[[unknown]]")]
    [InlineData("Layout.liquid", "[[#note]]never closed")]
    public async Task GetDesigns_LeavesOutADesignThatCannotBeUsed(string file, string content)
    {
        // Arrange
        Write("Good/design.json", """{ "name": "good", "displayName": "Good" }""");
        Write("Bad/design.json", """{ "name": "bad", "displayName": "Bad", "parameters": [{ "name": "note", "type": "Text" }] }""");
        Write("Bad/" + file, content);

        // Act & Assert
        Assert.Equal("good", Assert.Single(await ReadAsync()).Name);
    }

    [Fact]
    public async Task GetDesigns_WhenWhatIsSharedCannotBeRead_HasNone()
    {
        // Arrange
        Write("Shared/design.json", "{ not json");
        Write("Good/design.json", """{ "name": "good", "displayName": "Good" }""");

        // Act & Assert
        Assert.Empty(await ReadAsync());
    }

    public void Dispose()
        => Directory.Delete(_root, recursive: true);

    private Task<IReadOnlyList<ThemeStarterDesign>> ReadAsync()
        => ShippedDesigns.CreateProvider(new PhysicalFileProvider(_root)).GetDesignsAsync();

    private void Write(string path, string content)
    {
        var file = Path.Combine(_root, "Areas", ThemeDesignerConstants.Features.ThemeDesigner, "StarterDesigns", path);

        Directory.CreateDirectory(Path.GetDirectoryName(file));
        File.WriteAllText(file, content);
    }
}
