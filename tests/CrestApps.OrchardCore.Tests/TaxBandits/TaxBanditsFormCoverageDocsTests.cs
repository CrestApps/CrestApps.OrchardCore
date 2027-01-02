using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using CrestApps.OrchardCore.TaxBandits.Services;
using CrestApps.OrchardCore.Tests.Architecture;

namespace CrestApps.OrchardCore.Tests.TaxBandits;

/// <summary>
/// The docs say of every payroll form whether it can be e-filed: a form shipped without a row, or a row that says the
/// software files what it doesn't, fails here.
/// </summary>
public sealed partial class TaxBanditsFormCoverageDocsTests
{
    private const string FiledHeading = "### Filed from this software";

    [Fact]
    public void EveryShippedForm_IsListedOnce()
        => Assert.Equal(ShippedForms().Order(StringComparer.Ordinal), Rows(Section()).Order(StringComparer.Ordinal));

    [Fact]
    public void TheFirstTable_IsWhatTheModuleFiles()
    {
        var filed = Section().Split(FiledHeading)[1].Split("###")[0];

        Assert.Equal(
            ShippedForms().Where(form => TaxBanditsForms.NameOf(form) is not null).Order(StringComparer.Ordinal),
            Rows(filed).Order(StringComparer.Ordinal));
    }

    private static string Section()
        => File.ReadAllText(Path.Combine(Ratchet.RepositoryRoot, "src/CrestApps.Docs/docs/modules/taxbandits.md"))
            .Split("## Which forms can be e-filed")[1]
            .Split("\n## ")[0];

    private static List<string> Rows(string text)
        => [.. Row().Matches(text).Select(match => match.Groups[1].Value)];

    private static List<string> ShippedForms()
        => [.. Directory.EnumerateFiles(Path.Combine(Ratchet.RepositoryRoot, "src/Modules/CrestApps.OrchardCore.Payroll/Recipes"), "*tax-forms*.recipe.json")
            .SelectMany(file => JsonNode.Parse(File.ReadAllText(file))["steps"].AsArray())
            .SelectMany(step => step["Forms"]?.AsArray() ?? [])
            .Select(form => form["Name"].GetValue<string>())
            .Distinct(StringComparer.Ordinal)];

    [GeneratedRegex(@"^\| `([A-Z0-9a-z-]+)` \|", RegexOptions.Multiline | RegexOptions.CultureInvariant)]
    private static partial Regex Row();
}
