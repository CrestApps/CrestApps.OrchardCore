using System.Xml;

namespace CrestApps.OrchardCore.Learning.Moodle.Core.Records;

/// <summary>
/// Reads the rows of a table from an XML file of a backup, one at a time: only the row at hand is in memory, and
/// everything beside the way to the rows is passed over.
/// </summary>
internal static class MoodleRecordXml
{
    /// <summary>
    /// Reads the rows.
    /// </summary>
    /// <param name="path">The full path of the file.</param>
    /// <param name="part">Where the rows are in it.</param>
    /// <param name="constants">The columns with one value in the whole file.</param>
    /// <param name="maxCharacters">The most characters one row may hold.</param>
    /// <returns>The rows.</returns>
    /// <exception cref="InvalidDataException">The file is not well-formed, or a row is too large.</exception>
    public static IEnumerable<MoodleRecord> Read(string path, MoodleBackupTablePart part, IReadOnlyDictionary<string, string> constants, long maxCharacters)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 65_536, FileOptions.SequentialScan);
        using var reader = XmlReader.Create(stream, MoodleXml.Settings());

        var steps = part.Path.Split('/');
        var ids = new string[steps.Length];

        // How many elements of the way to the rows the reader is inside.
        var depth = 0;

        while (Next(() => reader.NodeType == XmlNodeType.None ? reader.MoveToContent() != XmlNodeType.None : !reader.EOF, path))
        {
            if (reader.NodeType == XmlNodeType.Element)
            {
                if (depth == steps.Length || reader.LocalName != steps[depth])
                {
                    Next(() => Skip(reader), path);

                    continue;
                }

                ids[depth] = reader.GetAttribute("id");

                if (depth == steps.Length - 1)
                {
                    MoodleRecord record = null;
                    Next(() => (record = ReadRow(reader, part, steps, ids, constants, maxCharacters)) is not null, path);

                    if (record is not null)
                    {
                        yield return record;
                    }

                    continue;
                }

                if (!reader.IsEmptyElement)
                {
                    depth++;
                }
            }
            else if (reader.NodeType == XmlNodeType.EndElement)
            {
                depth--;
            }

            if (!Next(reader.Read, path))
            {
                yield break;
            }
        }
    }

    // Leaves the reader after the row.
    private static MoodleRecord ReadRow(XmlReader reader, MoodleBackupTablePart part, string[] steps, string[] ids, IReadOnlyDictionary<string, string> constants, long maxCharacters)
    {
        var values = new Dictionary<string, string>(constants.Where(constant => constant.Value is not null), StringComparer.Ordinal);

        for (var i = 0; i < steps.Length; i++)
        {
            if (ids[i] is not null && part.Ids.TryGetValue(steps[i], out var column))
            {
                values[column] = ids[i];
            }
        }

        var left = maxCharacters;

        if (reader.IsEmptyElement)
        {
            reader.Read();
        }
        else
        {
            reader.Read();

            while (reader.NodeType != XmlNodeType.EndElement)
            {
                if (reader.NodeType == XmlNodeType.None)
                {
                    throw new XmlException("The file ends in the middle of a row.");
                }

                if (reader.NodeType == XmlNodeType.Element)
                {
                    ReadColumn(reader, part, values, ref left);
                }
                else
                {
                    reader.Read();
                }
            }

            reader.Read();
        }

        // Where a row was found is surer than what it says: a feedback leaves its course at 0.
        foreach (var (name, value) in constants)
        {
            if (value is not null)
            {
                values[name] = value;
            }
        }

        var id = ids[^1] ?? Key(part, values);

        return string.IsNullOrEmpty(id) ? null : new MoodleRecord(part.Table, id, values);
    }

    private static void ReadColumn(XmlReader reader, MoodleBackupTablePart part, Dictionary<string, string> values, ref long left)
    {
        var name = reader.LocalName;

        if (reader.GetAttribute("id") is { } id && part.Ids.TryGetValue(name, out var idColumn))
        {
            values[idColumn] = id;
        }

        if (reader.IsEmptyElement || part.Never.Contains(name))
        {
            reader.Skip();

            return;
        }

        var element = MoodleXml.ReadLeaf(reader, ref left);

        if (element is not null && element != MoodleBackupReader.NullValue)
        {
            values[part.Renamed.TryGetValue(name, out var column) ? column : name] = element;
        }
    }

    private static string Key(MoodleBackupTablePart part, Dictionary<string, string> values)
    {
        if (part.Key.Count == 0 || part.Key.Any(column => !values.ContainsKey(column)))
        {
            return null;
        }

        return string.Join(':', part.Key.Select(column => values[column]));
    }

    private static bool Skip(XmlReader reader)
    {
        reader.Skip();

        return true;
    }

    private static bool Next(Func<bool> read, string path)
    {
        try
        {
            return read();
        }
        catch (XmlException exception)
        {
            throw new InvalidDataException($"{Path.GetFileName(path)}: {exception.Message}", exception);
        }
    }
}
