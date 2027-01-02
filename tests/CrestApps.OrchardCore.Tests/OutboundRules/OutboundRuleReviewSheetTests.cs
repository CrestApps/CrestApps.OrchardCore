using static CrestApps.OrchardCore.Tests.OutboundRules.OutboundRulesKit;

namespace CrestApps.OrchardCore.Tests.OutboundRules;

/// <summary>
/// The sheets a lawyer reviews the rules on. Set <c>OUTBOUND_RULE_SHEETS</c> to a folder and run this class to write them
/// there.
/// </summary>
public sealed class OutboundRuleReviewSheetTests
{
    private const string FolderVariable = "OUTBOUND_RULE_SHEETS";

    [Theory]
    [InlineData("US")]
    [InlineData("CA")]
    public void TheSheets_HoldEveryRuleWithItsSourcesAndQuestions(string country)
    {
        // Act
        var sheet = OutboundRuleReviewSheets.Print(RuleSet, country);

        // Assert
        var definitions = RuleSet.Definitions.Where(definition => definition.Jurisdiction == country || definition.Jurisdiction.StartsWith(country + "-", StringComparison.Ordinal));

        Assert.All(definitions, definition =>
        {
            Assert.Contains($"`{definition.Id}`, content `{definition.Hash}`", sheet, StringComparison.Ordinal);
            Assert.All(definition.Sources, source => Assert.Contains(source.Url, sheet, StringComparison.Ordinal));
            Assert.All(definition.Questions, question => Assert.Contains(question, sheet, StringComparison.Ordinal));
        });

        if (Environment.GetEnvironmentVariable(FolderVariable) is { Length: > 0 } folder)
        {
            Directory.CreateDirectory(folder);
            File.WriteAllText(Path.Combine(folder, $"calling-rules-{country.ToLowerInvariant()}.md"), sheet);
        }
    }
}
