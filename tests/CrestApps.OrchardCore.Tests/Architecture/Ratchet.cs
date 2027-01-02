using System.Collections.Concurrent;
using System.Text;

namespace CrestApps.OrchardCore.Tests.Architecture;

/// <summary>
/// The pieces every shrink-only ratchet shares: the scan of the source tree, and the two comparisons against the
/// allowlist that record today's offenders.
/// </summary>
/// <remarks>
/// A ratchet holds each offender with a measure: a number of copies, of lines or of parameters. The first comparison
/// fails when an offender is new or its measure grew, always. The second looks for listed offenders that are gone or
/// whose measure dropped; one switch for every ratchet decides whether those fail (<see cref="RatchetDropPolicy"/>), and
/// <c>tests/lower-ratchets.ps1</c> lowers their entries, so a fix is locked in instead of leaving room for the problem to
/// come back.
/// </remarks>
internal static class Ratchet
{
    private static readonly Lazy<string> _repositoryRoot = new(ProjectReferenceRulesTests.FindRepositoryRoot);

    private static readonly ConcurrentDictionary<string, IReadOnlyList<SourceFile>> _listings = new(StringComparer.Ordinal);

    private static readonly ConcurrentDictionary<string, string> _texts = new(StringComparer.Ordinal);

    public static string RepositoryRoot => _repositoryRoot.Value;

    /// <summary>
    /// Lists the files under a folder of the repository, skipping build output, packages and generated assets.
    /// </summary>
    /// <param name="folder">The folder, relative to the repository root, such as <c>src</c>.</param>
    /// <param name="searchPattern">The file pattern, such as <c>*.cs</c>.</param>
    /// <remarks>
    /// The listing and the text of each file are read once per test run and shared by every ratchet, which keeps a
    /// dozen scans of ten thousand files from each walking and reading the tree again.
    /// </remarks>
    public static IReadOnlyList<SourceFile> EnumerateFiles(string folder, string searchPattern = "*.cs")
        => _listings.GetOrAdd($"{folder}|{searchPattern}", _ =>
        {
            var root = Path.Combine(RepositoryRoot, folder);

            return SourceTreeFiles.Enumerate(root, searchPattern, IsSkippedDirectory)
                .Select(file => new SourceFile(file, Path.GetRelativePath(RepositoryRoot, file).Replace('\\', '/')))
                .ToList();
        });

    /// <summary>
    /// Reads a file listed by <see cref="EnumerateFiles"/>, once per test run.
    /// </summary>
    public static string ReadAllText(SourceFile file)
        => _texts.GetOrAdd(file.FullPath, File.ReadAllText);

    /// <summary>
    /// Fails when an offender is not on the allowlist, or when its measure is above the one recorded.
    /// </summary>
    /// <param name="actual">Today's offenders and their measures.</param>
    /// <param name="allowed">The allowlist.</param>
    /// <param name="problem">What the offenders do, starting a sentence: "These files ...".</param>
    /// <param name="instead">What to do instead.</param>
    public static void AssertNothingAdded(IReadOnlyDictionary<string, int> actual, IReadOnlyDictionary<string, int> allowed, string problem, string instead)
    {
        var added = FindAdded(actual, allowed);

        Assert.True(added.Count == 0, BuildMessage($"{problem} {instead} The allowlist only shrinks: never add an entry or raise a number.", added));
    }

    /// <summary>
    /// Lists the offenders that are not on the allowlist, or whose measure is above the one recorded.
    /// </summary>
    /// <param name="actual">Today's offenders and their measures.</param>
    /// <param name="allowed">The allowlist.</param>
    public static List<string> FindAdded(IReadOnlyDictionary<string, int> actual, IReadOnlyDictionary<string, int> allowed)
        => [.. actual
            .Where(offender => offender.Value > allowed.GetValueOrDefault(offender.Key))
            .Select(offender => $"{offender.Key}: {offender.Value} (allowed {allowed.GetValueOrDefault(offender.Key)})")];

    /// <summary>
    /// Reports the allowlisted offenders that no longer offend, or offend less than recorded: a failure or a warning, as
    /// the switch in <c>tests/ratchets.json</c> says.
    /// </summary>
    /// <param name="actual">Today's offenders and their measures.</param>
    /// <param name="allowed">The allowlist.</param>
    /// <param name="allowlistName">Where the allowlist is, such as <c>MethodLengthRatchetTests._known</c>.</param>
    public static void AssertNothingStale(IReadOnlyDictionary<string, int> actual, IReadOnlyDictionary<string, int> allowed, string allowlistName)
        => RatchetDrops.Report(FindDrops(actual, allowed, allowlistName));

    /// <summary>
    /// Lists the allowlisted offenders that no longer offend, or offend less than recorded.
    /// </summary>
    /// <param name="actual">Today's offenders and their measures.</param>
    /// <param name="allowed">The allowlist.</param>
    /// <param name="allowlistName">Where the allowlist is, such as <c>MethodLengthRatchetTests._known</c>.</param>
    /// <param name="group">The inner dictionary, when the allowlist has one for each pattern.</param>
    public static List<RatchetDrop> FindDrops(IReadOnlyDictionary<string, int> actual, IReadOnlyDictionary<string, int> allowed, string allowlistName, string group = null)
        => [.. allowed
            .Where(entry => actual.GetValueOrDefault(entry.Key) < entry.Value)
            .Select(entry => new RatchetDrop(allowlistName, group, entry.Key, entry.Value, actual.GetValueOrDefault(entry.Key)))];

    public static string BuildMessage(string header, IEnumerable<string> lines)
    {
        var message = new StringBuilder().AppendLine(header);

        foreach (var line in lines.Order(StringComparer.Ordinal))
        {
            message.Append("    ").AppendLine(line);
        }

        return message.ToString();
    }

    /// <summary>
    /// Counts the line a position in a text is on, starting at one.
    /// </summary>
    public static int LineAt(string text, int index)
        => text.AsSpan(0, index).Count('\n') + 1;

    private static bool IsSkippedDirectory(string directory)
        => Path.GetFileName(directory) is "bin" or "obj" or "node_modules" or "wwwroot";

    public sealed record SourceFile(string FullPath, string RelativePath);
}
