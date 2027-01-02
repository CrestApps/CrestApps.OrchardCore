using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace CrestApps.OrchardCore.Verification.Inventory;

/// <summary>
/// The string constants of a side, found by the way code names them, such as <c>TicketsConstants.Features.Tickets</c>.
/// Nothing is compiled, so a constant is matched by the end of its full name.
/// </summary>
internal sealed class SourceConstants
{
    private const int MaxDepth = 8;

    private readonly Dictionary<string, List<Constant>> _byMember = new(StringComparer.Ordinal);

    /// <summary>
    /// Adds the constants a file declares.
    /// </summary>
    /// <param name="root">The parsed file.</param>
    public void Add(CompilationUnitSyntax root)
    {
        ArgumentNullException.ThrowIfNull(root);

        foreach (var field in root.DescendantNodes().OfType<FieldDeclarationSyntax>())
        {
            if (!field.Modifiers.Any(SyntaxKind.ConstKeyword) || field.Declaration.Type.ToString() != "string")
            {
                continue;
            }

            foreach (var variable in field.Declaration.Variables)
            {
                if (variable.Initializer is null)
                {
                    continue;
                }

                var name = $"{SourceNames.ContainingName(field)}.{variable.Identifier.ValueText}";

                if (!_byMember.TryGetValue(variable.Identifier.ValueText, out var constants))
                {
                    _byMember[variable.Identifier.ValueText] = constants = [];
                }

                constants.Add(new Constant(name, variable.Initializer.Value));
            }
        }
    }

    /// <summary>
    /// Works out the text of an expression, or returns <see langword="null"/> when it isn't built from constants.
    /// </summary>
    /// <param name="expression">The expression.</param>
    public string Resolve(ExpressionSyntax expression)
    {
        return Resolve(expression, 0);
    }

    /// <summary>
    /// Lists the last two parts of the name of each constant that has one of the values, which is how a file names it.
    /// </summary>
    /// <param name="values">The values to look for.</param>
    public IEnumerable<(string Reference, string Value)> FindReferences(IReadOnlySet<string> values)
    {
        foreach (var constant in _byMember.Values.SelectMany(constants => constants))
        {
            var value = Resolve(constant.Value);

            if (value is not null && values.Contains(value))
            {
                var parts = constant.Name.Split('.');

                // "Feature.Area" alone is the same in every module, so the name of the outer class stays.
                var outer = Array.FindLastIndex(parts, parts.Length - 2, part => part.EndsWith("Constants", StringComparison.Ordinal) || part.EndsWith("FeatureIds", StringComparison.Ordinal));
                var start = outer < 0
                    ? Math.Max(0, parts.Length - 2)
                    : outer;

                yield return (string.Join('.', parts.Skip(start)), value);
            }
        }
    }

    private string Resolve(
        ExpressionSyntax expression,
        int depth)
    {
        if (depth > MaxDepth)
        {
            return null;
        }

        return expression switch
        {
            LiteralExpressionSyntax literal when literal.IsKind(SyntaxKind.StringLiteralExpression) => literal.Token.ValueText,
            ParenthesizedExpressionSyntax parenthesized => Resolve(parenthesized.Expression, depth + 1),
            BinaryExpressionSyntax sum when sum.IsKind(SyntaxKind.AddExpression) => Concatenate(Resolve(sum.Left, depth + 1), Resolve(sum.Right, depth + 1)),
            InterpolatedStringExpressionSyntax interpolated => Interpolate(interpolated, depth),
            InvocationExpressionSyntax { Expression: IdentifierNameSyntax { Identifier.ValueText: "nameof" }, ArgumentList.Arguments.Count: 1 } nameOf => nameOf.ArgumentList.Arguments[0].ToString().Split('.').Last(),
            IdentifierNameSyntax or MemberAccessExpressionSyntax => Find(expression, depth),
            _ => null,
        };
    }

    private string Interpolate(
        InterpolatedStringExpressionSyntax interpolated,
        int depth)
    {
        var text = string.Empty;

        foreach (var content in interpolated.Contents)
        {
            var part = content is InterpolationSyntax interpolation
                ? Resolve(interpolation.Expression, depth + 1)
                : ((InterpolatedStringTextSyntax)content).TextToken.ValueText;

            if (part is null)
            {
                return null;
            }

            text += part;
        }

        return text;
    }

    private string Find(
        ExpressionSyntax expression,
        int depth)
    {
        var name = expression.ToString();

        if (!_byMember.TryGetValue(name.Split('.').Last(), out var constants))
        {
            return null;
        }

        var matches = constants
            .Where(constant => constant.Name == name || constant.Name.EndsWith("." + name, StringComparison.Ordinal))
            .ToList();

        if (matches.Count > 1)
        {
            // Two modules can have a class of the same name. The file sees its own namespace and the ones it uses.
            var visible = SourceNames.VisibleNamespaces(expression);
            var closest = matches
                .Where(constant => visible.Any(scope => constant.Name.StartsWith(scope + ".", StringComparison.Ordinal)))
                .OrderByDescending(constant => visible.Where(scope => constant.Name.StartsWith(scope + ".", StringComparison.Ordinal)).Max(scope => scope.Length))
                .ToList();

            if (closest.Count > 0)
            {
                matches = closest;
            }
        }

        return matches.Count == 0
            ? null
            : Resolve(matches[0].Value, depth + 1);
    }

    private static string Concatenate(
        string left,
        string right)
    {
        return left is null || right is null
            ? null
            : left + right;
    }

    private sealed record Constant(string Name, ExpressionSyntax Value);
}
