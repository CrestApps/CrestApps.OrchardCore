using System.Text;

namespace CrestApps.OrchardCore.ReferenceCompany;

/// <summary>
/// Reads a table from comma-separated text: the first line names the columns, a value with a comma, a quote or a line break is
/// in quotes, and a quote in it is written twice.
/// </summary>
public static class CsvTable
{
    /// <summary>
    /// Reads a table.
    /// </summary>
    /// <param name="name">The name of the table, for errors.</param>
    /// <param name="text">The text.</param>
    /// <returns>The rows.</returns>
    public static IReadOnlyList<ReferenceRow> Parse(string name, string text)
    {
        ArgumentNullException.ThrowIfNull(text);

        // A checkout with other line endings reads the same.
        var lines = ReadLines(name, text.ReplaceLineEndings("\n"));

        if (lines.Count == 0)
        {
            throw new InvalidOperationException($"The table '{name}' has no header.");
        }

        var columns = lines[0];
        var rows = new List<ReferenceRow>(lines.Count - 1);

        foreach (var line in lines.Skip(1))
        {
            if (line.Count != columns.Count)
            {
                throw new InvalidOperationException($"The row '{string.Join(',', line)}' of the table '{name}' has {line.Count} values for {columns.Count} columns.");
            }

            rows.Add(new ReferenceRow(name, columns.Zip(line).ToDictionary(cell => cell.First, cell => cell.Second, StringComparer.Ordinal)));
        }

        return rows;
    }

    private static List<List<string>> ReadLines(string name, string text)
    {
        var lines = new List<List<string>>();
        var line = new List<string>();
        var value = new StringBuilder();
        var quoted = false;
        var closed = false;

        for (var i = 0; i < text.Length; i++)
        {
            var character = text[i];

            if (quoted)
            {
                if (character != '"')
                {
                    value.Append(character);
                }
                else if (i + 1 < text.Length && text[i + 1] == '"')
                {
                    value.Append('"');
                    i++;
                }
                else
                {
                    quoted = false;
                    closed = true;
                }

                continue;
            }

            if (closed && character is not (',' or '\n'))
            {
                throw new InvalidOperationException($"The table '{name}' has text after a value in quotes: {value}.");
            }

            closed = false;

            switch (character)
            {
                case '"' when value.Length > 0:
                    throw new InvalidOperationException($"The table '{name}' has a quote inside a value that is not in quotes: {value}.");
                case '"':
                    quoted = true;
                    break;
                case ',':
                    line.Add(value.ToString());
                    value.Clear();
                    break;
                case '\n':
                    EndLine();
                    break;
                default:
                    value.Append(character);
                    break;
            }
        }

        if (quoted)
        {
            throw new InvalidOperationException($"The table '{name}' ends inside a value in quotes.");
        }

        if (value.Length > 0 || line.Count > 0)
        {
            EndLine();
        }

        return lines;

        void EndLine()
        {
            line.Add(value.ToString());
            value.Clear();

            if (line.Count > 1 || line[0].Length > 0)
            {
                lines.Add(line);
            }

            line = [];
        }
    }
}
