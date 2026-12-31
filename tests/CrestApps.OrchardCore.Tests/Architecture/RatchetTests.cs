using System.Text.RegularExpressions;

namespace CrestApps.OrchardCore.Tests.Architecture;

/// <summary>
/// What every ratchet does when an offender grows or shrinks, for each value of the one switch that decides it
/// (<c>whenAnOffenderShrinks</c> in <c>tests/ratchets.json</c>), and the command that lowers the allowlists.
/// </summary>
public sealed partial class RatchetTests
{
    private const string Offender = "src/Modules/Shop/ViewModels/ShopViewModels.cs";
    private const string MainRef = "refs/heads/main";
    private const string QueueRef = "refs/heads/gh-readonly-queue/main/pr-1802-0123456789abcdef";
    private const string PullRequestRef = "refs/pull/1802/merge";

    /// <summary>
    /// Issue #1802: a file is recorded with 6 public types. Two pull requests each move one type out and lower the entry
    /// to 5, so both are green. The same edit of the same line merges without a conflict: the file has 4 types and the
    /// entry says 5. Nobody did anything wrong, so the merge must not fail.
    /// </summary>
    [Theory]
    [InlineData("Fail", MainRef, true)]
    [InlineData("Fail", QueueRef, true)]
    [InlineData("Fail", PullRequestRef, true)]
    [InlineData("Fail", null, true)]
    [InlineData("Warn", MainRef, false)]
    [InlineData("Warn", QueueRef, false)]
    [InlineData("Warn", PullRequestRef, false)]
    [InlineData("Warn", null, false)]
    [InlineData("FailOnMain", MainRef, true)]
    [InlineData("FailOnMain", QueueRef, false)]
    [InlineData("FailOnMain", PullRequestRef, false)]
    [InlineData("FailOnMain", null, false)]
    public void TwoPullRequestsThatEachShrinkOneFile_FailOnlyWhereThePolicySaysSo(string policy, string gitRef, bool fails)
    {
        // Arrange
        var merged = new Dictionary<string, int> { [Offender] = 5 };
        var actual = new Dictionary<string, int> { [Offender] = 4 };

        // Act
        var drops = Ratchet.FindDrops(actual, merged, "ShopTests._known");
        var message = RatchetDrops.Describe(drops);

        // Assert
        Assert.Equal(new RatchetDrop("ShopTests._known", null, Offender, 5, 4), Assert.Single(drops));
        Assert.Equal(fails, RatchetDrops.Fail(Enum.Parse<RatchetDropPolicy>(policy), gitRef));
        Assert.Contains($"{Offender} is at 4, below the 5 recorded", message, StringComparison.Ordinal);
        Assert.Contains("./tests/lower-ratchets.ps1", message, StringComparison.Ordinal);
    }

    [Fact]
    public void AnOffenderThatIsGone_IsADropToZero()
    {
        // Act
        var drops = Ratchet.FindDrops(new Dictionary<string, int>(), new Dictionary<string, int> { [Offender] = 2 }, "ShopTests._known");

        // Assert
        Assert.Equal(0, Assert.Single(drops).Measure);
        Assert.Contains($"{Offender} no longer offends", RatchetDrops.Describe(drops), StringComparison.Ordinal);
    }

    /// <summary>
    /// Growth and new offenders are checked by <see cref="Ratchet.AssertNothingAdded"/>, which knows nothing of the
    /// switch, so they fail whatever it says.
    /// </summary>
    [Theory]
    [InlineData(6)]
    [InlineData(null)]
    public void AnOffenderThatGrew_OrIsNew_AlwaysFails(int? recorded)
    {
        // Arrange
        var allowed = new Dictionary<string, int>();

        if (recorded is { } measure)
        {
            allowed[Offender] = measure;
        }

        // Act
        var added = Ratchet.FindAdded(new Dictionary<string, int> { [Offender] = 7 }, allowed);

        // Assert
        Assert.Equal($"{Offender}: 7 (allowed {recorded ?? 0})", Assert.Single(added));
        Assert.DoesNotContain(typeof(Ratchet).GetMethod(nameof(Ratchet.AssertNothingAdded)).GetParameters(), parameter => parameter.ParameterType == typeof(RatchetDropPolicy));
    }

    [Fact]
    public void TheSwitch_IsOneLine_ThatNamesAKnownPolicy()
    {
        // Act
        var lines = File.ReadAllLines(Path.Combine(Ratchet.RepositoryRoot, RatchetDrops.SettingsPath)).Where(line => line.Contains(':', StringComparison.Ordinal));

        // Assert
        Assert.Matches(SwitchLine(), Assert.Single(lines));
        Assert.True(Enum.IsDefined(RatchetDrops.Policy));
    }

    [Fact]
    public void Lower_LowersAndDeletesEntries_AndLeavesEveryOtherLineAlone()
    {
        // Arrange
        var source = """
            public sealed partial class ShopTests
            {
                private static readonly Dictionary<string, int> _other = new(StringComparer.Ordinal)
                {
                    ["src/a.cs"] = 9,
                };

                private static readonly Dictionary<string, int> _known = new(StringComparer.Ordinal)
                {
                    // Why these are here { [ "].
                    ["src/a.cs"] = 9, // lower as it is paid down
                    ["src/b.cs: Method"] = 3,
                    ["src/c.cs"] = 2,
                    ["src/d.cs"] = 4,
                };
            }
            """.ReplaceLineEndings("\n");

        // Act
        var lowered = RatchetAllowlist.Lower(source, "_known", [
            new RatchetDrop("ShopTests._known", null, "src/a.cs", 9, 7),
            new RatchetDrop("ShopTests._known", null, "src/b.cs: Method", 3, 0),
            new RatchetDrop("ShopTests._known", null, "src/c.cs", 2, 1),
        ]);

        // Assert
        Assert.Equal(
            source
                .Replace("[\"src/a.cs\"] = 9, // lower", "[\"src/a.cs\"] = 7, // lower", StringComparison.Ordinal)
                .Replace("        [\"src/b.cs: Method\"] = 3,\n", string.Empty, StringComparison.Ordinal)
                .Replace("[\"src/c.cs\"] = 2", "[\"src/c.cs\"] = 1", StringComparison.Ordinal),
            lowered);
    }

    [Fact]
    public void Lower_LowersOnlyTheGroupOfTheDrop()
    {
        // Arrange
        var source = """
                private static readonly Dictionary<string, Dictionary<string, int>> _knownCopies = new(StringComparer.Ordinal)
                {
                    ["First()"] = new(StringComparer.OrdinalIgnoreCase)
                    {
                        ["src/a.cs"] = 2,
                    },
                    ["Second"] = new(StringComparer.OrdinalIgnoreCase)
                    {
                        ["src/a.cs"] = 2,
                    },
                };
            """.ReplaceLineEndings("\n");

        // Act
        var lowered = RatchetAllowlist.Lower(source, "_knownCopies", [new RatchetDrop("CopyTests._knownCopies", "Second", "src/a.cs", 2, 1)]);

        // Assert
        var second = source.IndexOf("Second", StringComparison.Ordinal);

        Assert.Equal(source[..second] + source[second..].Replace("= 2", "= 1", StringComparison.Ordinal), lowered);
    }

    [Theory]
    [InlineData("src/missing.cs", 2, 1)]
    [InlineData("src/a.cs", 2, 3)]
    [InlineData("src/a.cs", 2, 2)]
    public void Lower_RefusesToAddOrRaiseAnEntry(string key, int recorded, int measure)
    {
        // Arrange
        var source = """
                private static readonly Dictionary<string, int> _known = new(StringComparer.Ordinal)
                {
                    ["src/a.cs"] = 2,
                };
            """.ReplaceLineEndings("\n");

        // Act and assert
        Assert.Throws<InvalidOperationException>(() => RatchetAllowlist.Lower(source, "_known", [new RatchetDrop("ShopTests._known", null, key, recorded, measure)]));
    }

    /// <summary>
    /// The command finds each allowlist by the name its ratchet gives, so a renamed class or field must not leave one
    /// behind that is never lowered.
    /// </summary>
    [Fact]
    public void EveryAllowlistARatchetNames_IsFoundByTheCommand()
    {
        // Arrange
        var named = Directory.EnumerateFiles(RatchetAllowlist.Folder, "*.cs")
            .SelectMany(path => AllowlistName().Matches(File.ReadAllText(path)))
            .Select(match => (Class: match.Groups["class"].Value, Field: match.Groups["field"].Value))
            .Distinct()
            .ToList();

        // Assert
        Assert.True(named.Count >= 18, $"Only {named.Count} allowlists were found; the scan no longer matches how the ratchets name them.");

        foreach (var (className, field) in named)
        {
            Assert.Contains($" {field} = new", File.ReadAllText(RatchetAllowlist.FindFile($"{className}.{field}")), StringComparison.Ordinal);
        }
    }

    [GeneratedRegex(@"^\s*""whenAnOffenderShrinks""\s*:\s*""(?:Fail|Warn|FailOnMain)""\s*$")]
    private static partial Regex SwitchLine();

    [GeneratedRegex(@"\{nameof\((?<class>\w+Tests)\)\}\.\{nameof\((?<field>_known\w*|_existing)\)\}")]
    private static partial Regex AllowlistName();
}
