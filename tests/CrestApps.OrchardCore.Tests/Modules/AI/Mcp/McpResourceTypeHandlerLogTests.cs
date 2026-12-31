using CrestApps.Core.AI.Mcp;
using CrestApps.OrchardCore.AI.Mcp.Handlers;
using CrestApps.OrchardCore.Tests.Architecture;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace CrestApps.OrchardCore.Tests.Modules.AI.Mcp;

/// <summary>
/// A client chooses the values of a resource's address, and the library decodes them. Every resource type handler of the
/// module cleans them with <c>SanitizeLogValue()</c> before it logs them, a new one too: the handlers are found by their
/// base class.
/// </summary>
public sealed class McpResourceTypeHandlerLogTests
{
    // What a handler logs that is a number.
    private static readonly string[] _numbers = ["page", "visible.Count"];

    [Fact]
    public void EveryResourceTypeHandler_CleansTheValuesItLogs()
    {
        // Arrange
        var module = typeof(ContentByTypeResourceTypeHandler).Assembly;
        var expected = module.GetTypes().Where(type => type.IsSubclassOf(typeof(McpResourceTypeHandlerBase))).Select(type => type.Name).Order().ToArray();
        var folder = Path.Combine(ProjectReferenceRulesTests.FindRepositoryRoot(), "src", "Modules", module.GetName().Name, "Handlers");
        var handlers = Directory.EnumerateFiles(folder, "*.cs", SearchOption.AllDirectories)
            .SelectMany(file => CSharpSyntaxTree.ParseText(File.ReadAllText(file)).GetRoot().DescendantNodes().OfType<ClassDeclarationSyntax>())
            .Where(type => type.BaseList?.Types.Any(baseType => baseType.Type.ToString() == nameof(McpResourceTypeHandlerBase)) == true)
            .ToArray();

        // Act
        var uncleaned = handlers.SelectMany(handler => LoggedValues(handler)
            .Where(value => !_numbers.Contains(value) && !value.EndsWith(".SanitizeLogValue()", StringComparison.Ordinal))
            .Select(value => $"{handler.Identifier.ValueText}: {value}"));

        // Assert
        Assert.NotEmpty(expected);
        Assert.Equal(expected, handlers.Select(handler => handler.Identifier.ValueText).Order());
        Assert.Empty(uncleaned);
    }

    [Fact]
    public void AnException_IsNoValueToClean_ButItsMessageIs()
    {
        // Arrange
        const string source = """
            class Handler : McpResourceTypeHandlerBase
            {
                void Read(string name)
                {
                    try { }
                    catch (Exception exception)
                    {
                        _logger.LogError(exception, "Can't read {Name}: {Message}", name, exception.Message);
                    }
                }
            }
            """;
        var handler = CSharpSyntaxTree.ParseText(source, cancellationToken: TestContext.Current.CancellationToken).GetRoot(TestContext.Current.CancellationToken).DescendantNodes().OfType<ClassDeclarationSyntax>().Single();

        // Act
        var values = LoggedValues(handler);

        // Assert
        Assert.Equal(["name", "exception.Message"], values);
    }

    private static IEnumerable<string> LoggedValues(ClassDeclarationSyntax handler)
    {
        return handler.DescendantNodes()
            .OfType<InvocationExpressionSyntax>()
            .Where(call => call.Expression is MemberAccessExpressionSyntax { Expression: IdentifierNameSyntax { Identifier.ValueText: "_logger" } } member &&
                member.Name.Identifier.ValueText.StartsWith("Log", StringComparison.Ordinal))
            .SelectMany(call => call.ArgumentList.Arguments)
            .Where(argument => argument.Expression is not LiteralExpressionSyntax && !IsCaughtException(argument.Expression))
            .Select(argument => argument.Expression.ToString());
    }

    // An exception goes to the logger as it is, and no message template shows it.
    private static bool IsCaughtException(ExpressionSyntax expression)
    {
        return expression is IdentifierNameSyntax name &&
            name.Ancestors().OfType<CatchClauseSyntax>().Any(clause => clause.Declaration?.Identifier.ValueText == name.Identifier.ValueText);
    }
}
