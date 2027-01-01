using System.Globalization;
using System.Text.RegularExpressions;

namespace CrestApps.OrchardCore.Tests.Architecture;

/// <summary>
/// Writes lower numbers into the allowlists of the ratchets, which are dictionaries in the source of their tests. It
/// only lowers a number or deletes an entry: an offender that grew or is new still fails its ratchet.
/// </summary>
internal static partial class RatchetAllowlist
{
    /// <summary>
    /// Gets the folder the ratchets are in.
    /// </summary>
    public static string Folder { get; } = Path.Combine(Ratchet.RepositoryRoot, "tests", "CrestApps.OrchardCore.Tests", "Architecture");

    /// <summary>
    /// Writes today's measures of the offenders that shrank into the files of their allowlists.
    /// </summary>
    /// <param name="drops">The offenders that shrank.</param>
    public static void Lower(IEnumerable<RatchetDrop> drops)
    {
        foreach (var allowlist in drops.GroupBy(drop => drop.Allowlist, StringComparer.Ordinal))
        {
            var path = FindFile(allowlist.Key);

            File.WriteAllText(path, Lower(File.ReadAllText(path), FieldOf(allowlist.Key), allowlist));
        }
    }

    /// <summary>
    /// Finds the file an allowlist is in: the <c>.Allowlist.cs</c> part of its test class when the field is there, or the
    /// class's own file.
    /// </summary>
    /// <param name="allowlist">The allowlist, as class and field.</param>
    public static string FindFile(string allowlist)
    {
        var field = FieldOf(allowlist);
        var className = allowlist[..^(field.Length + 1)];

        return new[] { $"{className}.Allowlist.cs", $"{className}.cs" }
            .Select(name => Path.Combine(Folder, name))
            .FirstOrDefault(path => File.Exists(path) && Declaration(File.ReadAllText(path), field) >= 0)
            ?? throw new InvalidOperationException($"The allowlist '{allowlist}' was not found in {Folder}.");
    }

    /// <summary>
    /// Lowers the entries of one allowlist in the source it is written in.
    /// </summary>
    /// <param name="source">The source.</param>
    /// <param name="field">The dictionary, such as <c>_known</c>.</param>
    /// <param name="drops">The offenders that shrank.</param>
    /// <returns>The source with the lower numbers.</returns>
    public static string Lower(string source, string field, IEnumerable<RatchetDrop> drops)
    {
        foreach (var drop in drops)
        {
            source = Lower(source, field, drop);
        }

        return source;
    }

    private static string Lower(string source, string field, RatchetDrop drop)
    {
        if (drop.Measure >= drop.Recorded)
        {
            throw new InvalidOperationException($"'{drop.Key}' did not shrink ({drop.Recorded} to {drop.Measure}); an allowlist is never raised.");
        }

        var (start, end) = Block(source, Declaration(source, field));

        if (drop.Group is not null)
        {
            var group = source.IndexOf($"[\"{drop.Group}\"] = new", start, end - start, StringComparison.Ordinal);

            (start, end) = Block(source, group);
        }

        foreach (Match entry in Entry().Matches(source[start..end]))
        {
            if (entry.Groups["key"].Value != drop.Key)
            {
                continue;
            }

            var measure = entry.Groups["measure"];

            return drop.Measure == 0
                ? source.Remove(start + entry.Index, entry.Length)
                : source.Remove(start + measure.Index, measure.Length).Insert(start + measure.Index, drop.Measure.ToString(CultureInfo.InvariantCulture));
        }

        throw new InvalidOperationException($"'{drop.Key}' has no entry in '{field}'; an allowlist never gets a new one.");
    }

    private static int Declaration(string source, string field)
        => source.IndexOf($" {field} = new", StringComparison.Ordinal);

    // The text between the braces of the initializer that follows a position.
    private static (int Start, int End) Block(string source, int position)
    {
        if (position < 0)
        {
            throw new InvalidOperationException("The allowlist, or its group, was not found.");
        }

        var code = CSharpSourceMask.CommentsAndLiterals(source);
        var open = code.IndexOf('{', position);

        return (open + 1, CSharpSourceMask.FindClosing(code, open));
    }

    private static string FieldOf(string allowlist)
        => allowlist[(allowlist.LastIndexOf('.') + 1)..];

    // A whole line: ["key"] = 12, // why
    [GeneratedRegex(@"^[ \t]*\[""(?<key>[^""\r\n]+)""\][ \t]*=[ \t]*(?<measure>\d+),[^\n]*\n", RegexOptions.Multiline)]
    private static partial Regex Entry();
}
