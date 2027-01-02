using System.Text.Json;
using CrestApps.OrchardCore.AI.Core;
using Microsoft.Extensions.AI;

namespace CrestApps.OrchardCore.Tests.AI;

/// <summary>
/// A model sends true, false and numbers as JSON values, and some send them as text. The shared readers of the AI tools
/// take both, and say when a value is something else instead of treating it as not given.
/// </summary>
public sealed class AIModuleToolsArgumentTests
{
    [Theory]
    [InlineData("true", true, true)]
    [InlineData("false", true, false)]
    [InlineData("\"true\"", true, true)]
    [InlineData("\"False\"", true, false)]
    [InlineData("null", true, null)]
    [InlineData("\"yes\"", false, null)]
    [InlineData("1", false, null)]
    [InlineData("{}", false, null)]
    public void TryReadBool_ReadsJsonValuesAndText(string json, bool read, bool? expected)
    {
        // Arrange
        var arguments = new AIFunctionArguments { ["flag"] = JsonSerializer.Deserialize<JsonElement>(json) };

        // Act & Assert
        Assert.Equal(read, AIModuleTools.TryReadBool(arguments, "flag", out var value));
        Assert.Equal(expected, value);
    }

    [Theory]
    [InlineData("5", true, 5)]
    [InlineData("\"5\"", true, 5)]
    [InlineData("null", true, null)]
    [InlineData("\"many\"", false, null)]
    [InlineData("2.5", false, null)]
    [InlineData("true", false, null)]
    public void TryReadInt_ReadsJsonValuesAndText(string json, bool read, int? expected)
    {
        // Arrange
        var arguments = new AIFunctionArguments { ["take"] = JsonSerializer.Deserialize<JsonElement>(json) };

        // Act & Assert
        Assert.Equal(read, AIModuleTools.TryReadInt(arguments, "take", out var value));
        Assert.Equal(expected, value);
    }

    [Theory]
    [InlineData("14900", true, "14900")]
    [InlineData("12.50", true, "12.50")]
    [InlineData("\"12.50\"", true, "12.50")]
    [InlineData("\"\"", true, null)]
    [InlineData("null", true, null)]
    [InlineData("\"1,5\"", false, null)]
    [InlineData("\"much\"", false, null)]
    [InlineData("true", false, null)]
    public void TryReadDecimal_ReadsJsonValuesAndText(string json, bool read, string expected)
    {
        // Arrange
        var arguments = new AIFunctionArguments { ["amount"] = JsonSerializer.Deserialize<JsonElement>(json) };

        // Act & Assert
        Assert.Equal(read, AIModuleTools.TryReadDecimal(arguments, "amount", out var value));
        Assert.Equal(expected, value?.ToString(System.Globalization.CultureInfo.InvariantCulture));
    }

    [Theory]
    [InlineData("""["ana", " ben ", "", "Ana"]""", true, "ana|ben")]
    [InlineData("""[12, "ben"]""", true, "12|ben")]
    [InlineData("\"ana, ben\"", true, "ana|ben")]
    [InlineData("\"[\\\"ana\\\", \\\"ben\\\"]\"", true, "ana|ben")]
    [InlineData("\"\"", true, "")]
    [InlineData("null", true, "")]
    [InlineData("""{"name":"ana"}""", false, "")]
    [InlineData("""[{"name":"ana"}]""", false, "")]
    public void TryReadStrings_ReadsArraysAndText(string json, bool read, string expected)
    {
        // Arrange
        var arguments = new AIFunctionArguments { ["people"] = JsonSerializer.Deserialize<JsonElement>(json) };

        // Act & Assert
        Assert.Equal(read, AIModuleTools.TryReadStrings(arguments, "people", out var values));
        Assert.Equal(expected, string.Join('|', values));
    }

    [Fact]
    public void AMissingArgument_IsReadAsNotGiven_AndAPlainValueAsItself()
    {
        // Arrange
        var arguments = new AIFunctionArguments { ["flag"] = true, ["flagText"] = "true", ["take"] = 7, ["takeText"] = "7", ["empty"] = null };

        // Act & Assert
        Assert.True(AIModuleTools.TryReadBool(arguments, "missing", out var missing));
        Assert.Null(missing);
        Assert.True(AIModuleTools.TryReadInt(arguments, "empty", out var empty));
        Assert.Null(empty);
        Assert.True(AIModuleTools.TryReadBool(arguments, "flag", out var flag) && flag == true);
        Assert.True(AIModuleTools.TryReadBool(arguments, "flagText", out var flagText) && flagText == true);
        Assert.True(AIModuleTools.TryReadInt(arguments, "take", out var take) && take == 7);
        Assert.True(AIModuleTools.TryReadInt(arguments, "takeText", out var takeText) && takeText == 7);
    }
}
