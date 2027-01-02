using System.IO;

namespace CrestApps.OrchardCore.Tests.Architecture.OutboundPaths;

/// <summary>
/// The reviewed list of outbound paths, kept in <c>outbound-paths.txt</c> beside this file. A line is
/// <c>site | assembly | type | method | primitive | rows</c> for a method that reaches a carrier, or
/// <c>entry | assembly | type | method | rows</c> for the place a path without a carrier call of its own is entered.
/// The rows are those of table 2.2 of the plan (<c>V1</c> to <c>V23</c> for calls, <c>T1</c> to <c>T13</c> for texts),
/// or <c>no contact: reason</c> when the method only reads or manages something at the carrier.
/// </summary>
internal sealed class OutboundPathList
{
    private const string NoContact = "no contact:";

    private OutboundPathList()
    {
    }

    /// <summary>
    /// Gets the reviewed sites with the rows they belong to.
    /// </summary>
    public Dictionary<OutboundPathSite, IReadOnlyList<string>> Sites { get; } = [];

    /// <summary>
    /// Gets the reviewed entries with the rows they belong to.
    /// </summary>
    public List<(string AssemblyName, string Method, IReadOnlyList<string> Rows)> Entries { get; } = [];

    /// <summary>
    /// Gets the lines that could not be read, with what is wrong.
    /// </summary>
    public List<string> Errors { get; } = [];

    /// <summary>
    /// Gets the rows of table 2.2.
    /// </summary>
    public static IReadOnlyList<string> Rows { get; } =
    [
        .. Enumerable.Range(1, 23).Select(number => $"V{number}"),
        .. Enumerable.Range(1, 13).Select(number => $"T{number}"),
    ];

    /// <summary>
    /// Reads the list from the repository.
    /// </summary>
    public static OutboundPathList Read()
    {
        var path = Path.Combine(
            ProjectReferenceRulesTests.FindRepositoryRoot(),
            "tests",
            "CrestApps.OrchardCore.Tests",
            "Architecture",
            "OutboundPaths",
            "outbound-paths.txt");

        return Parse(File.ReadAllLines(path));
    }

    /// <summary>
    /// Reads the list from its lines.
    /// </summary>
    /// <param name="lines">The lines.</param>
    public static OutboundPathList Parse(IEnumerable<string> lines)
    {
        var list = new OutboundPathList();

        foreach (var line in lines.Select(line => line.Trim()).Where(line => line.Length > 0 && line[0] != '#'))
        {
            var parts = line.Split('|', StringSplitOptions.TrimEntries);
            var rows = ReadRows(parts[^1]);

            if (rows is null)
            {
                list.Errors.Add($"{line}: the last column names rows of table 2.2, or '{NoContact} reason'.");
            }
            else if (parts is ["site", _, _, _, _, _])
            {
                list.Sites[new OutboundPathSite(parts[1], parts[2], parts[3], parts[4])] = rows;
            }
            else if (parts is ["entry", _, _, _, _] && rows.Count > 0)
            {
                list.Entries.Add((parts[1], $"{parts[2]}.{parts[3]}", rows));
            }
            else
            {
                list.Errors.Add($"{line}: a line is 'site | assembly | type | method | primitive | rows' or 'entry | assembly | type | method | rows'.");
            }
        }

        return list;
    }

    private static List<string> ReadRows(string column)
    {
        if (column.StartsWith(NoContact, StringComparison.Ordinal))
        {
            return column.Length > NoContact.Length + 1 ? [] : null;
        }

        var rows = column.Split(',', StringSplitOptions.TrimEntries).ToList();

        return rows.TrueForAll(row => Rows.Contains(row, StringComparer.Ordinal)) ? rows : null;
    }
}
