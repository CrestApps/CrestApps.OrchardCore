using CrestApps.OrchardCore.AI.Mcp.Drivers;

namespace CrestApps.OrchardCore.Tests.Mcp;

/// <summary>
/// A prompt or resource that code or a recipe set and the catalog does not list is shown as unavailable and kept on
/// save; before, saving the settings page dropped it.
/// </summary>
public sealed class McpServerHostSettingsSelectionTests
{
    [Fact]
    public void Saving_KeepsTheNamesTheCatalogDoesNotList_AndChangesOnlyTheListedOnes()
    {
        var known = new HashSet<string>(["greeting", "summary"], StringComparer.OrdinalIgnoreCase);

        var saved = McpServerHostSettingsDisplayDriver.KeepSelection(
            posted: ["summary", "tampered"],
            saved: ["greeting", "code-registered"],
            known);

        Assert.Equal(["summary", "code-registered"], saved);
    }
}
