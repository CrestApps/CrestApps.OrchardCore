using System.Text.RegularExpressions;

namespace CrestApps.OrchardCore.Tests.Architecture;

/// <summary>
/// What a tax agency decides (rates, limits, lists of states and their taxes) is data a recipe brings, never C#. The
/// files that still hold some are listed with the item of the payroll tax plan that moves them (01-P9), and the list
/// only shrinks.
/// </summary>
public sealed partial class HardCodedTaxRulesRatchetTests
{
    private static readonly string[] _folders =
    [
        "src/Abstractions/CrestApps.OrchardCore.Payroll.Abstractions",
        "src/Abstractions/CrestApps.OrchardCore.Taxation.Abstractions",
        "src/Core/CrestApps.OrchardCore.Payroll.Core",
        "src/Core/CrestApps.OrchardCore.Taxation.Core",
        "src/Modules/CrestApps.OrchardCore.Payroll",
        "src/Modules/CrestApps.OrchardCore.Payroll.LocalTaxes",
        "src/Modules/CrestApps.OrchardCore.Taxation",
    ];

    private static readonly Dictionary<string, int> _allowed = new(StringComparer.Ordinal)
    {
        ["src/Abstractions/CrestApps.OrchardCore.Payroll.Abstractions/Models/PayCodeStateTreatment.cs"] = 1, // 01-P9-7.
        ["src/Abstractions/CrestApps.OrchardCore.Payroll.Abstractions/Services/IGarnishmentOrderManager.cs"] = 1, // 01-P9-6.
        ["src/Core/CrestApps.OrchardCore.Payroll.Core/Calculation/SalariedHours.cs"] = 1, // A full-time week, when a contract says no hours: not a tax figure.
        ["src/Core/CrestApps.OrchardCore.Payroll.Core/UnitedStates/FederalLiabilitySchedule.cs"] = 1, // 01-P9-5.
        ["src/Core/CrestApps.OrchardCore.Payroll.Core/UnitedStates/QualifiedOvertime.cs"] = 1, // 01-P9-6.
        ["src/Core/CrestApps.OrchardCore.Payroll.Core/UnitedStates/WageFiles/StateWageSums.cs"] = 1, // 01-P9-8.
        ["src/Core/CrestApps.OrchardCore.Payroll.Core/Canada/CanadaLevies.cs"] = 1, // 01-P9-5.
        ["src/Core/CrestApps.OrchardCore.Payroll.Core/Canada/CanadaTaxAgencies.cs"] = 1, // 01-P9-5.
        ["src/Core/CrestApps.OrchardCore.Payroll.Core/Services/Garnishments.cs"] = 1, // 01-P9-6.
        ["src/Core/CrestApps.OrchardCore.Payroll.Core/Services/PayCodeSeeder.cs"] = 1, // The multipliers a new pay code starts with: not a tax figure, and a person edits them.
        ["src/Core/CrestApps.OrchardCore.Taxation.Core/UnitedStates/UnitedStatesLocalTaxes.cs"] = 1, // 01-P9-3.
        ["src/Core/CrestApps.OrchardCore.Taxation.Core/UnitedStates/UnitedStatesReciprocity.cs"] = 1, // 01-P9-2.
        ["src/Core/CrestApps.OrchardCore.Taxation.Core/UnitedStates/UnitedStatesStateCertificates.cs"] = 1, // 01-P9-4.
        ["src/Core/CrestApps.OrchardCore.Taxation.Core/UnitedStates/UnitedStatesStateIncomeTax.cs"] = 1, // 01-P9-3.
        ["src/Core/CrestApps.OrchardCore.Taxation.Core/UnitedStates/UnitedStatesStateWageTaxes.cs"] = 1, // 01-P9-3.
        ["src/Core/CrestApps.OrchardCore.Taxation.Core/Canada/CanadaIncomeTax.cs"] = 1, // 01-P9-3 and 01-P9-4.
        ["src/Modules/CrestApps.OrchardCore.Payroll/DataSources/StateWageFileFormat.cs"] = 1, // 01-P9-8.
        ["src/Modules/CrestApps.OrchardCore.Payroll/DataSources/StateWageRecordsDataSet.cs"] = 1, // 01-P9-8.
        ["src/Modules/CrestApps.OrchardCore.Payroll.LocalTaxes/Services/LocalTaxPlaces.cs"] = 1, // 01-P9-8.
        ["src/Modules/CrestApps.OrchardCore.Payroll.LocalTaxes/Services/LocalTaxSuggestionService.cs"] = 1, // 01-P9-8.
    };

    [Fact]
    public void NoNewHardCodedTaxRules()
    {
        var actual = Measure();

        Ratchet.AssertNothingAdded(actual, _allowed, "These files hold a tax rate, an amount or a list of states in C#.", "Put it in a recipe (docs/engineering/big-bets/01-payroll-tax-all-states.md, phase 9).");
        Ratchet.AssertNothingStale(actual, _allowed, nameof(HardCodedTaxRulesRatchetTests));
    }

    [Theory]
    [InlineData("private const decimal Rate = 0.0595m;", true)]
    [InlineData("GarnishmentType.StudentLoan => 15m,", true)]
    [InlineData("string[] states = [\"AL\", \"AR\", \"AZ\"];", true)]
    [InlineData("string[] codes = [\"US-MD\", \"US-VA\"];", true)]
    [InlineData("private const string City = \"US-MI-DETROIT\";", true)]
    [InlineData("var share = percent / 100m;", false)]
    [InlineData("Math.Round(amount, 2) - 0.01m", false)]
    [InlineData("var weeks = 52m / periods;", false)]
    [InlineData("// 5.95% is 0.0595m in \"US-MD\"", false)]
    [InlineData("var federal = \"US-FIT\";", false)]
    [InlineData("var employee = \"US-SS-EE\";", false)]
    public void TheGuard_FindsRatesAndLists(string code, bool found)
        => Assert.Equal(found, IsHardCoded(code));

    // One per file and not a count: a list being moved may still get a line until its item is done.
    private static Dictionary<string, int> Measure()
        => _folders
            .SelectMany(folder => Ratchet.EnumerateFiles(folder))
            .Where(file => IsHardCoded(Ratchet.ReadAllText(file)))
            .ToDictionary(file => file.RelativePath, _ => 1, StringComparer.Ordinal);

    private static bool IsHardCoded(string source)
    {
        var code = CSharpSourceMask.Comments(source);

        return Amount().IsMatch(code) || Place().IsMatch(code) || States().IsMatch(code);
    }

    // A decimal other than the ones arithmetic needs: 0, 1, 2, a cent, a percent, and the months and weeks of a year.
    [GeneratedRegex(@"(?<![\w.])(?!(?:0|1|2|7|12|52|100|0\.01)m\b)\d[\d_]*(?:\.\d+)?m\b", RegexOptions.CultureInvariant)]
    private static partial Regex Amount();

    // A state, a province or a place in one. The federal taxes a form reads by name, such as US-FIT or US-SS-EE, aren't places.
    [GeneratedRegex(@"""(?:US|CA)-(?!SS-)[A-Z]{2}(?:-[A-Z0-9-]+)?""", RegexOptions.CultureInvariant)]
    private static partial Regex Place();

    [GeneratedRegex(@"""[A-Z]{2}""\s*,\s*""[A-Z]{2}""\s*,\s*""[A-Z]{2}""", RegexOptions.CultureInvariant)]
    private static partial Regex States();
}
