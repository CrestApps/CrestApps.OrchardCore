using System.Text.RegularExpressions;

namespace CrestApps.OrchardCore.Tests.Architecture;

/// <summary>
/// An AI tool asks <c>AIToolCallerPrincipal</c> who is calling: it never tests <c>Identity.IsAuthenticated</c> itself. A
/// browser key and the A2A host's key are authenticated but stand for no one: a tool that tests the flag gives every
/// visitor who uses the key the Authenticated role's rights, and the key's one user ID. <c>AIToolCallerUsageTests</c>
/// stops a tool that takes the caller from the request or the user accessor.
/// </summary>
public sealed partial class AIToolCallerSignInArchitectureTests
{
    // Read what the flag is tested for before you add a file here.
    private static readonly string[] _reviewed =
    [
        // The owner of a content item: whether Orchard Core made the person of the request the owner, and whether that person
        // is the tool's caller, whose trust is checked first.
        "src/Modules/CrestApps.OrchardCore.AI.Agent/Contents/CreateOrUpdateContentTool.cs",

        // Whether the cart needs a cookie. The request of a key or an application never gets here.
        "src/Modules/CrestApps.OrchardCore.AgenticCommerce/AI/AddToStoreCartTool.cs",

        // Two visitors are never taken for the same person.
        "src/Modules/CrestApps.OrchardCore.AgenticCommerce/AI/AgentCommerceToolBase.cs",
    ];

    [Fact]
    public void NoAITool_TestsForASignedInCallerItself()
    {
        // Act
        var offenders = Ratchet.EnumerateFiles("src")
            .Where(file => IsToolFile(Ratchet.ReadAllText(file)) && SignInTestPattern().IsMatch(CSharpSourceMask.CommentsAndLiterals(Ratchet.ReadAllText(file))))
            .Select(file => file.RelativePath)
            .Except(_reviewed)
            .Order(StringComparer.Ordinal)
            .ToList();

        // Assert
        Assert.True(
            offenders.Count == 0,
            "These AI tools test Identity.IsAuthenticated. Use AIToolCallerPrincipal.GetSignedIn, or GetRightsHolder for a tool open to visitors: " + string.Join(", ", offenders));
    }

    [Theory]
    [InlineData("internal sealed class MyTool : AICopilotTool { bool X(U user) => user.Identity.IsAuthenticated; }", true)]
    [InlineData("internal sealed class MyTool : AIFunction { bool X(U user) => user?.Identity?.IsAuthenticated == true; }", true)]
    [InlineData("internal sealed class MyTool : AIFunction { bool X(S s) => s.User is { Identity.IsAuthenticated: true }; }", true)]
    [InlineData("internal sealed class MyTool : AIFunction { int X(M m) => m.Count(s => s.IsAuthenticated); }", false)]
    [InlineData("internal sealed class MyDriver : DisplayDriver { bool X(U user) => user?.Identity?.IsAuthenticated == true; }", false)]
    public void TheScan_FindsAToolThatTestsTheFlag(string source, bool expected)
        => Assert.Equal(expected, IsToolFile(source) && SignInTestPattern().IsMatch(source));

    // A tool, or the base class of a module's tools.
    private static bool IsToolFile(string source)
        => ToolClassPattern().IsMatch(source);

    // Every tool derives from AIFunction, a module's ...ToolBase, or a base such as AICopilotTool and ImportRecipeBaseTool.
    [GeneratedRegex(@"\bclass\s+\w+(?:<[^>{]*>)?\s*(?:\([^)]*\)\s*)?:\s*(?:AIFunction|\w*Tools?(?:Base)?)\b", RegexOptions.CultureInvariant)]
    private static partial Regex ToolClassPattern();

    [GeneratedRegex(@"\bIdentity\??\.IsAuthenticated\b", RegexOptions.CultureInvariant)]
    private static partial Regex SignInTestPattern();
}
