using System.Text.RegularExpressions;

namespace CrestApps.OrchardCore.Tests.Banking;

/// <summary>
/// Payments wait for the check of an unverified account instead of ending. Whoever makes an account unverified says with it
/// that nothing is known against its number.
/// </summary>
public sealed class BankAccountUnverifiedCallersTests
{
    // Each with the reason why waiting is right.
    private static readonly Dictionary<string, string> _callers = new()
    {
        ["AchReturnService.cs"] = "The bank corrected the account, so it is the same one, and warrants the numbers.",
        ["SmallDepositsObserver.cs"] = "The deposits never reached the bank, so it said nothing about the account.",
        ["NachaPrenoteVerifier.cs"] = "The test entry never reached the bank, so it said nothing about the account.",
        ["BankAccountService.cs"] = "Somebody entered other numbers. That is reported as such, which ends what the old ones paid.",
    };

    [Fact]
    public void OnlyAnAccountNothingIsKnownAgainst_IsMadeUnverified()
    {
        // Arrange
        var makesUnverified = new Regex(@"\b(?:TrySetStatus|ChangeStatusAsync|Move)\([^;]*?BankAccountStatus\.Unverified", RegexOptions.CultureInvariant, TimeSpan.FromSeconds(10));
        var source = Path.Combine(FindRepositoryRoot(), "src");

        // Only what references Banking can do it, so the rest of the source is not read.
        var projects = new[] { "Abstractions", "Core", "Modules" }
            .SelectMany(group => Directory.EnumerateDirectories(Path.Combine(source, group)))
            .Where(project => Directory.EnumerateFiles(project, "*.csproj").Any(file =>
                Path.GetFileName(file).StartsWith("CrestApps.OrchardCore.Banking", StringComparison.Ordinal) || File.ReadAllText(file).Contains("CrestApps.OrchardCore.Banking.", StringComparison.Ordinal)));

        // Act
        var callers = projects
            .SelectMany(project => SourceTreeFiles.Enumerate(project, "*.cs", directory => SourceTreeFiles.IsBuildOutputDirectory(directory) || Path.GetFileName(directory) == "node_modules"))
            .Where(file => File.ReadAllText(file) is var text && text.Contains("BankAccountStatus.Unverified", StringComparison.Ordinal) && makesUnverified.IsMatch(text))
            .Select(Path.GetFileName)
            .Order(StringComparer.Ordinal)
            .ToList();

        // Assert
        Assert.True(
            callers.SequenceEqual(_callers.Keys.Order(StringComparer.Ordinal)),
            $"These files make a bank account unverified: {string.Join(", ", callers)}. What is to be paid from it then waits for a check. Use BankAccountStatus.Failed for a number that is known not to work; otherwise add the file here with the reason why waiting is right.");
    }

    private static string FindRepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);

        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "AGENTS.md")))
        {
            directory = directory.Parent;
        }

        return directory?.FullName ?? throw new InvalidOperationException("The repository root was not found.");
    }
}
