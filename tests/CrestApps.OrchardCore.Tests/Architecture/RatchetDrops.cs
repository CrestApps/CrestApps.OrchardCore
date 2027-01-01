using System.Text.Json;

namespace CrestApps.OrchardCore.Tests.Architecture;

/// <summary>
/// Handles the offenders that shrank, the same way for every ratchet: the switch in <c>tests/ratchets.json</c> decides
/// whether they fail the test, and <c>tests/lower-ratchets.ps1</c> writes today's numbers into the allowlists.
/// </summary>
internal static class RatchetDrops
{
    /// <summary>
    /// The file that holds the switch, relative to the repository root. The JavaScript ratchet reads it too.
    /// </summary>
    public const string SettingsPath = "tests/ratchets.json";

    /// <summary>
    /// The environment variable <c>tests/lower-ratchets.ps1</c> sets to have the allowlists lowered instead of checked.
    /// </summary>
    public const string LowerVariable = "LOWER_RATCHETS";

    private const string MainRef = "refs/heads/main";

    private static readonly Lazy<RatchetDropPolicy> _policy = new(ReadPolicy);

    /// <summary>
    /// Gets what the switch says.
    /// </summary>
    public static RatchetDropPolicy Policy => _policy.Value;

    /// <summary>
    /// Returns whether a drop fails the test.
    /// </summary>
    /// <param name="policy">What the switch says.</param>
    /// <param name="gitRef">The branch the build runs for, as GitHub Actions names it in <c>GITHUB_REF</c>. The merge
    /// queue and pull requests build refs of their own, so only a push to main is main.</param>
    public static bool Fail(RatchetDropPolicy policy, string gitRef)
        => policy == RatchetDropPolicy.Fail || (policy == RatchetDropPolicy.FailOnMain && gitRef == MainRef);

    /// <summary>
    /// Fails, warns or lowers the allowlists for the offenders that shrank.
    /// </summary>
    /// <param name="drops">The offenders that shrank.</param>
    public static void Report(IReadOnlyCollection<RatchetDrop> drops)
    {
        if (drops.Count == 0)
        {
            return;
        }

        if (Environment.GetEnvironmentVariable(LowerVariable) is "1" or "true")
        {
            RatchetAllowlist.Lower(drops);

            return;
        }

        var message = Describe(drops);

        Assert.False(Fail(Policy, Environment.GetEnvironmentVariable("GITHUB_REF")), message);
        TestContext.Current.AddWarning(message);
    }

    /// <summary>
    /// Lists the offenders that shrank, and names the command that records it.
    /// </summary>
    public static string Describe(IReadOnlyCollection<RatchetDrop> drops)
        => Ratchet.BuildMessage(
            "Offenders were fixed. Run ./tests/lower-ratchets.ps1 to lower the allowlists, so the problem cannot come back:",
            drops.Select(drop => $"{drop.Allowlist}{(drop.Group is null ? null : $" ({drop.Group})")}: {drop.Key} {(drop.Measure == 0 ? "no longer offends." : $"is at {drop.Measure}, below the {drop.Recorded} recorded.")}"));

    private static RatchetDropPolicy ReadPolicy()
    {
        using var settings = JsonDocument.Parse(File.ReadAllText(Path.Combine(Ratchet.RepositoryRoot, SettingsPath)));

        return Enum.Parse<RatchetDropPolicy>(settings.RootElement.GetProperty("whenAnOffenderShrinks").GetString());
    }
}
