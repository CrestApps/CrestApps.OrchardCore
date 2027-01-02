using System.Text.RegularExpressions;

namespace CrestApps.OrchardCore.Tests.Architecture;

/// <summary>
/// A service that erases personal data from its logs asks for the redactor provider <c>AddLogRedaction()</c> adds, by its
/// key. The provider without a key belongs to whichever module registers one first, and may erase nothing.
/// </summary>
public sealed partial class LogRedactorProviderArchitectureTests
{
    private const string Key = "[FromKeyedServices(LogDataClassifications.RedactorProviderKey)]";

    [Fact]
    public void EveryService_AsksForTheRedactorProviderOfTheLogs()
    {
        // Arrange
        var asked = 0;
        var withoutKey = new List<string>();

        // Act: the constructor of an abstract class gets the provider from the class that extends it.
        foreach (var file in Ratchet.EnumerateFiles("src"))
        {
            var source = Ratchet.ReadAllText(file);

            foreach (Match parameter in RedactorProviderParameter().Matches(source))
            {
                asked++;

                if (parameter.Groups["attribute"].Value != Key && !AbstractClass().IsMatch(source))
                {
                    withoutKey.Add(file.RelativePath);
                }
            }
        }

        // Assert
        Assert.True(asked > 5, $"Only {asked} parameters were read; the scan no longer matches the source.");
        Assert.True(withoutKey.Count == 0, $"Mark the redactor provider with {Key}:{Environment.NewLine}{string.Join(Environment.NewLine, withoutKey)}");
    }

    [GeneratedRegex(@"(?<attribute>\[[^\]\r\n]*\])?\s*\bIRedactorProvider\s+\w+\s*[,)]")]
    private static partial Regex RedactorProviderParameter();

    [GeneratedRegex(@"\babstract (?:partial )?class ")]
    private static partial Regex AbstractClass();
}
