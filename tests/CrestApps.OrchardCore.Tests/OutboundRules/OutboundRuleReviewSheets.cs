using System.Globalization;
using System.Text;
using System.Text.Json;
using CrestApps.OrchardCore.OutboundRules.Data;

namespace CrestApps.OrchardCore.Tests.OutboundRules;

/// <summary>
/// Prints the rules for the lawyer who reviews them: one page for each rule with what it says, its values in every
/// version, where it comes from, and what the lawyer is asked.
/// </summary>
internal static class OutboundRuleReviewSheets
{
    private static readonly JsonSerializerOptions _options = new(JsonSerializerDefaults.Web) { WriteIndented = true };

    /// <summary>
    /// Returns the sheets of one country, its states or provinces included, as Markdown.
    /// </summary>
    public static string Print(OutboundRuleSet ruleSet, string country)
    {
        var sheet = new StringBuilder();
        var places = ruleSet.Jurisdictions.Where(place => OutboundRuleSet.GetCountry(place.Code) == country).ToArray();

        sheet.Append(CultureInfo.InvariantCulture, $"# Calling and texting rules: {ruleSet.GetJurisdiction(country).Name}\n\n");
        sheet.Append(CultureInfo.InvariantCulture, $"Rule set {ruleSet.Version}. Each page is one rule as the software applies it. Please mark each one as right, or write what is wrong, and answer its questions. Dates are the first and last day at the called person's place.\n");

        foreach (var place in places)
        {
            foreach (var definition in ruleSet.GetDefinitions(place.Code))
            {
                AddRule(sheet, place, definition);
            }
        }

        foreach (var place in places.Where(place => place.Coverage == OutboundJurisdictionCoverage.CountryOnly))
        {
            sheet.Append(CultureInfo.InvariantCulture, $"\n---\n\n## {place.Name}: no rule of its own\n\n- Id: `place:{place.Code}`, content `{place.Hash}`\n");
            AddSources(sheet, place.Sources);
            AddQuestions(sheet, place.Questions);
        }

        return sheet.ToString();
    }

    private static void AddRule(StringBuilder sheet, OutboundJurisdiction place, OutboundRuleDefinition definition)
    {
        sheet.Append(CultureInfo.InvariantCulture, $"\n---\n\n## {place.Name}: {definition.Family}\n\n**{definition.Statement}**\n\n");
        sheet.Append(CultureInfo.InvariantCulture, $"- Id: `{definition.Id}`, content `{definition.Hash}`\n");
        sheet.Append(CultureInfo.InvariantCulture, $"- Applies to: {Join(definition.AppliesTo.Channels, "calls and texts")}; purposes: {Join(definition.AppliesTo.Purposes, "every one")}; made by: {Join(definition.AppliesTo.Technologies.Select(item => item.ToString()), "anybody")}\n");

        if (definition.AppliesTo.ExemptionsNotApplied.Length > 0)
        {
            sheet.Append(CultureInfo.InvariantCulture, $"- Exemptions the software does not use: {Join(definition.AppliesTo.ExemptionsNotApplied, null)}\n");
        }

        if (place.Holidays.Length > 0 && definition.Family == OrchardCore.OutboundRules.OutboundRuleFamilies.Hours)
        {
            sheet.Append(CultureInfo.InvariantCulture, $"- Holidays: {Join(place.Holidays.Select(holiday => holiday.Name), null)}\n");
        }

        foreach (var version in definition.Versions)
        {
            sheet.Append(CultureInfo.InvariantCulture, $"\n### From {version.EffectiveFrom:yyyy-MM-dd}{(version.EffectiveTo is DateOnly to ? $" to {to:yyyy-MM-dd}" : string.Empty)}\n\n");
            sheet.Append("```json\n").Append(JsonSerializer.Serialize(version.Parameters, _options)).Append("\n```\n");
            sheet.Append(version.Overridable ? "\nA person who dials by hand can set it aside, with a reason.\n" : "\nNobody can set it aside.\n");

            if (!string.IsNullOrEmpty(version.Quote))
            {
                sheet.Append(CultureInfo.InvariantCulture, $"\n> {version.Quote}\n");
            }
        }

        AddSources(sheet, definition.Sources);
        AddQuestions(sheet, definition.Questions);
        sheet.Append("\nRight as it is: [ ]   Wrong: ______________________   Name, date: ______________________\n");
    }

    private static void AddSources(StringBuilder sheet, OutboundRuleSource[] sources)
    {
        sheet.Append("\n### Sources\n\n");

        foreach (var source in sources)
        {
            sheet.Append(CultureInfo.InvariantCulture, $"- [{source.Instrument}, {source.Section}]({source.Url}), read {source.ReadOn:yyyy-MM-dd}{(source.IsSecondary ? ", through a summary" : string.Empty)}\n");
        }
    }

    private static void AddQuestions(StringBuilder sheet, string[] questions)
    {
        sheet.Append("\n### Questions\n\n");

        for (var i = 0; i < questions.Length; i++)
        {
            sheet.Append(CultureInfo.InvariantCulture, $"{i + 1}. {questions[i]}\n");
        }
    }

    private static string Join(IEnumerable<string> values, string whenEmpty)
    {
        var text = string.Join(", ", values);

        return text.Length == 0 ? whenEmpty : text;
    }
}
