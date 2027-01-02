using System.Globalization;
using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace CrestApps.OrchardCore.Verification.Inventory;

/// <summary>
/// Reads the steps of a data migration class.
/// </summary>
internal static partial class MigrationReader
{
    /// <summary>
    /// The base class of every data migration.
    /// </summary>
    public const string BaseClass = "DataMigration";

    /// <summary>
    /// Reads a class.
    /// </summary>
    /// <param name="type">The class.</param>
    /// <param name="types">The classes of the side, for the steps a base class holds.</param>
    public static MigrationEntry Read(
        TypeDeclarationSyntax type,
        SourceTypes types)
    {
        var lastVersion = 0;
        var updateSteps = new SortedSet<int>();

        foreach (var method in types.WithBases(type).SelectMany(declaration => declaration.Members.OfType<MethodDeclarationSyntax>()))
        {
            var match = StepName().Match(method.Identifier.ValueText);

            if (!match.Success)
            {
                continue;
            }

            if (match.Groups["from"].Success)
            {
                var from = int.Parse(match.Groups["from"].Value, CultureInfo.InvariantCulture);
                updateSteps.Add(from);
                lastVersion = Math.Max(lastVersion, from + 1);
            }

            foreach (var version in ReturnedVersions(method))
            {
                lastVersion = Math.Max(lastVersion, version);
            }
        }

        return new MigrationEntry(SourceNames.FullName(type), lastVersion, [.. updateSteps]);
    }

    private static IEnumerable<int> ReturnedVersions(MethodDeclarationSyntax method)
    {
        // A lambda inside the step returns to somebody else.
        var returned = method
            .DescendantNodes(node => node is not AnonymousFunctionExpressionSyntax and not LocalFunctionStatementSyntax)
            .OfType<ReturnStatementSyntax>()
            .Select(statement => statement.Expression)
            .Append(method.ExpressionBody?.Expression);

        foreach (var expression in returned)
        {
            foreach (var version in Versions(expression))
            {
                yield return version;
            }
        }
    }

    private static IEnumerable<int> Versions(ExpressionSyntax expression)
    {
        return expression switch
        {
            LiteralExpressionSyntax { Token.Value: int version } => [version],
            ParenthesizedExpressionSyntax inner => Versions(inner.Expression),
            ConditionalExpressionSyntax choice => Versions(choice.WhenTrue).Concat(Versions(choice.WhenFalse)),
            SwitchExpressionSyntax choice => choice.Arms.SelectMany(arm => Versions(arm.Expression)),
            InvocationExpressionSyntax { ArgumentList.Arguments.Count: 1 } call => Versions(call.ArgumentList.Arguments[0].Expression),
            _ => [],
        };
    }

    [GeneratedRegex("^(Create|UpdateFrom(?<from>[0-9]+))(Async)?$")]
    private static partial Regex StepName();
}
