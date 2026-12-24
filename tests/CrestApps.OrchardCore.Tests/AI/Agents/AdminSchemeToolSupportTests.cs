using CrestApps.OrchardCore.AI.Agent.AdminSchemes;

namespace CrestApps.OrchardCore.Tests.AI.Agents;

/// <summary>
/// The admin color scheme tools write colors as #rrggbb and make scheme ids the theme accepts.
/// </summary>
public sealed class AdminSchemeToolSupportTests
{
    [Theory]
    [InlineData("#0D0820", "#0d0820")]
    [InlineData(" #abc ", "#aabbcc")]
    [InlineData("0d0820", null)]
    [InlineData("#12345", null)]
    [InlineData("blue", null)]
    public void Colors_AreWrittenAsLowercaseRrggbb(string value, string expected)
    {
        Assert.Equal(expected, AdminSchemeToolSupport.NormalizeColor(value));
    }

    [Theory]
    [InlineData("Quantum Core", "quantum-core")]
    [InlineData("  ACME / Brand 2026 ", "acme-brand-2026")]
    [InlineData("2026 Brand", "scheme-2026-brand")]
    [InlineData("!!!", "scheme")]
    public void ANewId_IsLowercaseLettersDigitsAndDashes_StartingWithALetter(string name, string expected)
    {
        Assert.Equal(expected, AdminSchemeToolSupport.NewId(name, new HashSet<string>()));
    }

    [Fact]
    public void ANewId_IsNotOneAlreadyTaken()
    {
        var taken = new HashSet<string> { "quantum-core", "quantum-core-2" };

        Assert.Equal("quantum-core-3", AdminSchemeToolSupport.NewId("Quantum Core", taken));
    }
}
