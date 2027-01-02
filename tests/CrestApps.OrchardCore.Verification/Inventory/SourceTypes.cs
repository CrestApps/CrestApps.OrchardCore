using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace CrestApps.OrchardCore.Verification.Inventory;

/// <summary>
/// The classes of a side and what they derive from, matched by simple name because nothing is compiled.
/// </summary>
internal sealed class SourceTypes
{
    private readonly Dictionary<string, List<TypeDeclarationSyntax>> _byName = new(StringComparer.Ordinal);

    /// <summary>
    /// Adds the classes of a file.
    /// </summary>
    /// <param name="root">The parsed file.</param>
    public void Add(CompilationUnitSyntax root)
    {
        ArgumentNullException.ThrowIfNull(root);

        foreach (var type in root.DescendantNodes().OfType<TypeDeclarationSyntax>())
        {
            if (type is InterfaceDeclarationSyntax)
            {
                continue;
            }

            if (!_byName.TryGetValue(type.Identifier.ValueText, out var declarations))
            {
                _byName[type.Identifier.ValueText] = declarations = [];
            }

            declarations.Add(type);
        }
    }

    /// <summary>
    /// Determines whether a class derives from a base class, directly or through other classes of the side.
    /// </summary>
    /// <param name="type">The class.</param>
    /// <param name="baseName">The simple name of the base class.</param>
    public bool DerivesFrom(
        TypeDeclarationSyntax type,
        string baseName)
    {
        return BasesOf(type, []).Contains(baseName);
    }

    /// <summary>
    /// Lists the declarations of a class: its own parts first, then those of its base classes.
    /// </summary>
    /// <param name="type">The class.</param>
    public IEnumerable<TypeDeclarationSyntax> WithBases(TypeDeclarationSyntax type)
    {
        var fullName = SourceNames.FullName(type);

        return Declarations(type.Identifier.ValueText)
            .Where(declaration => SourceNames.FullName(declaration) == fullName)
            .Concat(BasesOf(type, []).SelectMany(Declarations));
    }

    /// <summary>
    /// Determines whether a class can only be a base class.
    /// </summary>
    /// <param name="type">The class.</param>
    public static bool IsAbstract(TypeDeclarationSyntax type)
    {
        return type.Modifiers.Any(SyntaxKind.AbstractKeyword);
    }

    private IEnumerable<TypeDeclarationSyntax> Declarations(string name)
    {
        return _byName.GetValueOrDefault(name) ?? [];
    }

    private HashSet<string> BasesOf(
        TypeDeclarationSyntax type,
        HashSet<string> found)
    {
        foreach (var declaration in Declarations(type.Identifier.ValueText).Where(other => SourceNames.FullName(other) == SourceNames.FullName(type)))
        {
            foreach (var baseType in declaration.BaseList?.Types ?? default(SeparatedSyntaxList<BaseTypeSyntax>))
            {
                var name = SourceNames.SimpleName(baseType.Type);

                if (!found.Add(name))
                {
                    continue;
                }

                foreach (var parent in Declarations(name))
                {
                    BasesOf(parent, found);
                }
            }
        }

        return found;
    }
}
