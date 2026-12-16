using System.Text.RegularExpressions;

namespace CrestApps.OrchardCore.Tests.Architecture;

/// <summary>
/// An AI tool asks <c>ToolCallerIdentity</c> who is calling: it never tests <c>Identity.IsAuthenticated</c> itself, nor
/// takes the caller from the request or the user accessor to hand on. A browser key and the A2A host's key are
/// authenticated but stand for no one: a tool that does either gives every visitor who uses the key the Authenticated
/// role's rights, and the key's one user id.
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

    [Fact]
    public void NoAITool_TakesTheCallerFromTheRequestItself()
    {
        // Act
        var offenders = Ratchet.EnumerateFiles("src")
            .Where(file => IsToolFile(Ratchet.ReadAllText(file)) && DirectCallerPattern().IsMatch(CSharpSourceMask.CommentsAndLiterals(Ratchet.ReadAllText(file))))
            .Select(file => file.RelativePath)
            .Order(StringComparer.Ordinal)
            .ToList();

        // Assert
        Assert.True(
            offenders.Count == 0,
            "These AI tools take the caller from the request or the user accessor. Use ToolCallerIdentity.GetSignedInCaller, GetRightsHolder (for a tool open to visitors) or GetCaller: " + string.Join(", ", offenders));
    }

    [Theory]
    [InlineData("internal sealed class MyTool : AIFunction { U X(S s) => s.GetService<IHttpContextAccessor>()?.HttpContext?.User; }", true)]
    [InlineData("internal sealed class MyTool : AICopilotTool { U X(S s) => s.GetService<IUserAccessor>()?.User; }", true)]
    [InlineData("internal sealed class MyTool(A a) : ImportRecipeBaseTool { U X(H httpContext) => httpContext.User; }", true)]
    [InlineData("internal sealed class MyTool : MyToolBase { bool X(H httpContext) => ToolCallerIdentity.IsKey(httpContext?.User); }", false)]
    [InlineData("internal sealed class MyController : Controller { U X() => HttpContext.User; }", false)]
    public void TheScan_FindsAToolThatTakesTheCaller(string source, bool expected)
        => Assert.Equal(expected, IsToolFile(source) && DirectCallerPattern().IsMatch(source));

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

    // The caller from the request or the user accessor, unless it goes straight to ToolCallerIdentity.
    [GeneratedRegex(@"(?<!ToolCallerIdentity\.\w+\()\bhttpContext\??\.User\b|\bGet(?:Required)?Service<IUserAccessor>|\buserAccessor\??\.User\b", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase)]
    private static partial Regex DirectCallerPattern();

    // Every tool derives from AIFunction, a module's ...ToolBase, or a base such as AICopilotTool and ImportRecipeBaseTool.
    [GeneratedRegex(@"\bclass\s+\w+(?:<[^>{]*>)?\s*(?:\([^)]*\)\s*)?:\s*(?:AIFunction|\w*Tools?(?:Base)?)\b", RegexOptions.CultureInvariant)]
    private static partial Regex ToolClassPattern();

    [GeneratedRegex(@"\bIdentity\??\.IsAuthenticated\b", RegexOptions.CultureInvariant)]
    private static partial Regex SignInTestPattern();
}
