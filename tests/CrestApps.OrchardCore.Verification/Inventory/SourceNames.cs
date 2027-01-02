using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace CrestApps.OrchardCore.Verification.Inventory;

/// <summary>
/// Names of parsed code.
/// </summary>
internal static class SourceNames
{
    /// <summary>
    /// Gets the full name of the type or namespace around a node.
    /// </summary>
    /// <param name="node">The node.</param>
    public static string ContainingName(SyntaxNode node)
    {
        var parts = new List<string>();

        for (var parent = node.Parent; parent is not null; parent = parent.Parent)
        {
            if (parent is BaseTypeDeclarationSyntax type)
            {
                parts.Add(type.Identifier.ValueText);
            }
            else if (parent is BaseNamespaceDeclarationSyntax scope)
            {
                parts.Add(scope.Name.ToString());
            }
        }

        parts.Reverse();

        return string.Join('.', parts);
    }

    /// <summary>
    /// Gets the full name of a type.
    /// </summary>
    /// <param name="type">The declaration.</param>
    public static string FullName(BaseTypeDeclarationSyntax type)
    {
        var container = ContainingName(type);

        return container.Length == 0
            ? type.Identifier.ValueText
            : $"{container}.{type.Identifier.ValueText}";
    }

    /// <summary>
    /// Lists the namespaces a node sees without a full name: its own, the ones around that, and the ones the file uses.
    /// </summary>
    /// <param name="node">The node.</param>
    public static IReadOnlyCollection<string> VisibleNamespaces(SyntaxNode node)
    {
        var root = (CompilationUnitSyntax)node.SyntaxTree.GetRoot();
        var scopes = root.DescendantNodes()
            .OfType<UsingDirectiveSyntax>()
            .Where(directive => directive.Alias is null && directive.Name is not null)
            .Select(directive => directive.Name.ToString())
            .ToHashSet(StringComparer.Ordinal);

        var current = ContainingName(node);

        while (current.Length > 0)
        {
            scopes.Add(current);

            var dot = current.LastIndexOf('.');
            current = dot < 0
                ? string.Empty
                : current.Substring(0, dot);
        }

        return scopes;
    }

    /// <summary>
    /// Gets the name of a base type without its namespace and type arguments.
    /// </summary>
    /// <param name="type">The type as written.</param>
    public static string SimpleName(TypeSyntax type)
    {
        return type switch
        {
            QualifiedNameSyntax qualified => SimpleName(qualified.Right),
            SimpleNameSyntax simple => simple.Identifier.ValueText,
            _ => type.ToString(),
        };
    }
}
