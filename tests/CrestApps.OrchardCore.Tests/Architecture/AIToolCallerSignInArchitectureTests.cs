using System.Text.RegularExpressions;

namespace CrestApps.OrchardCore.Tests.Architecture;

/// <summary>
/// An AI tool asks <c>ToolCallerIdentity</c> who is calling and never tests <c>Identity.IsAuthenticated</c> itself. A
/// browser key and the A2A host's key are authenticated but stand for no one: a tool that only tests the flag gives every
/// visitor who uses the key the Authenticated role's rights, and the key's one user id.
/// </summary>
public sealed partial class AIToolCallerSignInArchitectureTests
{
    [Fact]
    public void NoAITool_TestsForASignedInCallerItself()
    {
        // Act
        var offenders = Ratchet.EnumerateFiles("src")
            .Where(file => IsToolFile(Ratchet.ReadAllText(file)) && SignInTestPattern().IsMatch(CSharpSourceMask.CommentsAndLiterals(Ratchet.ReadAllText(file))))
            .Select(file => file.RelativePath)
            .Order(StringComparer.Ordinal)
            .ToList();

        // Assert
        Assert.True(
            offenders.Count == 0,
            "These AI tools test Identity.IsAuthenticated. Use ToolCallerIdentity.GetSignedInCaller, GetRightsHolder (for a tool open to visitors) or IsSignedIn: " + string.Join(", ", offenders));
    }

    [Theory]
    [InlineData("internal sealed class MyTool : AIFunction { bool X(U user) => user?.Identity?.IsAuthenticated == true; }", true)]
    [InlineData("internal sealed class MyTool : AIFunction { bool X(S s) => s.User is { Identity.IsAuthenticated: true }; }", true)]
    [InlineData("internal sealed class MyTool : AIFunction { int X(M m) => m.Count(s => s.IsAuthenticated); }", false)]
    [InlineData("internal sealed class MyDriver : DisplayDriver { bool X(U user) => user?.Identity?.IsAuthenticated == true; }", false)]
    public void TheScan_FindsAToolThatTestsTheFlag(string source, bool expected)
        => Assert.Equal(expected, IsToolFile(source) && SignInTestPattern().IsMatch(source));

    // A tool, or the base class of a module's tools.
    private static bool IsToolFile(string source)
        => ToolClassPattern().IsMatch(source);

    [GeneratedRegex(@"\bclass\s+\w+\s*:\s*(?:AIFunction\b|\w*Tool(?:s)?Base\b)", RegexOptions.CultureInvariant)]
    private static partial Regex ToolClassPattern();

    [GeneratedRegex(@"\bIdentity\??\.IsAuthenticated\b", RegexOptions.CultureInvariant)]
    private static partial Regex SignInTestPattern();
}
