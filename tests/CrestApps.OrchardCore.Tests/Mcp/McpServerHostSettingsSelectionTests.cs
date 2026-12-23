using CrestApps.OrchardCore.AI.Mcp.Drivers;
using CrestApps.OrchardCore.AI.Mcp.Services;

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

    [Theory]
    [InlineData(true, new[] { "summary" })]
    [InlineData(false, new[] { "summary", "code-registered" })]
    public void ASavedNameTheCatalogDoesNotList_CanBeUnticked_OnlyByAUserWhoMayPickEveryTool(bool mayPickAll, string[] expected)
    {
        var known = new HashSet<string>(["greeting", "summary"], StringComparer.OrdinalIgnoreCase);

        var saved = McpServerHostSettingsDisplayDriver.KeepSelection(
            posted: ["summary"],
            saved: ["code-registered"],
            known,
            mayPickAll);

        Assert.Equal(expected, saved);
    }

    [Fact]
    public void ASavedNameTheCatalogDoesNotList_StaysWhenAUserWhoMayPickEveryToolLeavesItTicked()
    {
        var known = new HashSet<string>(["summary"], StringComparer.OrdinalIgnoreCase);

        var saved = McpServerHostSettingsDisplayDriver.KeepSelection(
            posted: ["summary", "code-registered", "tampered"],
            saved: ["code-registered"],
            known,
            mayRemoveUnknown: true);

        Assert.Equal(["summary", "code-registered"], saved);
    }

    /// <summary>
    /// An allowed host that can never match, because it has a scheme, a port or a path, is refused when it is added.
    /// Before, it was saved and every request was refused without a reason.
    /// </summary>
    [Theory]
    [InlineData("example.com", true)]
    [InlineData("*.example.com", true)]
    [InlineData("localhost", true)]
    [InlineData("10.0.0.1", true)]
    [InlineData("[::1]", true)]
    [InlineData("*", true)]
    [InlineData("https://example.com", false)]
    [InlineData("example.com:8080", false)]
    [InlineData("example.com/mcp", false)]
    [InlineData("*.", false)]
    [InlineData("exa*mple.com", false)]
    [InlineData(" ", false)]
    public void AnAllowedHost_IsAHostName(string value, bool expected)
        => Assert.Equal(expected, McpProtectedResource.IsHostPattern(value));
}
