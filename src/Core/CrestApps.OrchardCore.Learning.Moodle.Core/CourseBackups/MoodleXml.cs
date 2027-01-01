using System.Buffers;
using System.Text;
using System.Xml;
using System.Xml.Linq;

namespace CrestApps.OrchardCore.Learning.Moodle.Core;

/// <summary>
/// Reads the XML files of a backup: no DTD, no resolver, and a limit on what is kept in memory. A file of a large course
/// is mostly people's records (attempts, submissions, grades), so those can be left out while it is read.
/// </summary>
internal static class MoodleXml
{
    private const int BufferLength = 8192;

    /// <summary>
    /// Loads a file without some of its elements.
    /// </summary>
    /// <param name="path">The full path.</param>
    /// <param name="maxCharacters">The most characters to keep.</param>
    /// <param name="skipped">The names of the elements to leave out with all they hold, or <see langword="null"/>.</param>
    /// <returns>The root element, or <see langword="null"/> when the file is not well-formed, has a DTD or keeps too much.</returns>
    public static XElement Load(string path, long maxCharacters, IReadOnlySet<string> skipped = null)
    {
        try
        {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
            using var reader = XmlReader.Create(stream, Settings());
            var left = maxCharacters;

            return reader.MoveToContent() == XmlNodeType.Element ? ReadElement(reader, skipped, ref left) : null;
        }
        catch (Exception exception) when (exception is XmlException or IOException)
        {
            return null;
        }
    }

    /// <summary>
    /// The settings every XML file of a backup is read with.
    /// </summary>
    public static XmlReaderSettings Settings()
        => new()
        {
            DtdProcessing = DtdProcessing.Prohibit,
            XmlResolver = null,
            IgnoreComments = true,
            IgnoreProcessingInstructions = true,
            MaxCharactersFromEntities = 1024,
        };

    /// <summary>
    /// Reads the element the reader is on, and leaves the reader after it.
    /// </summary>
    /// <param name="reader">The reader, on an element.</param>
    /// <param name="skipped">The names of the elements to leave out, or <see langword="null"/>.</param>
    /// <param name="left">How many characters may still be kept.</param>
    /// <returns>The element.</returns>
    public static XElement ReadElement(XmlReader reader, IReadOnlySet<string> skipped, ref long left)
    {
        var root = Start(reader, ref left);

        if (reader.IsEmptyElement)
        {
            reader.Read();

            return root;
        }

        var current = root;
        reader.Read();

        while (true)
        {
            switch (reader.NodeType)
            {
                case XmlNodeType.Element when skipped?.Contains(reader.LocalName) == true:
                    reader.Skip();

                    continue;

                case XmlNodeType.Element:
                    var child = Start(reader, ref left);
                    current.Add(child);

                    if (!reader.IsEmptyElement)
                    {
                        current = child;
                    }

                    break;

                case XmlNodeType.EndElement when current == root:
                    reader.Read();

                    return root;

                case XmlNodeType.EndElement:
                    current = current.Parent;

                    break;

                case XmlNodeType.Text or XmlNodeType.CDATA or XmlNodeType.SignificantWhitespace:
                    current.Add(new XText(ReadText(reader, ref left)));

                    break;

                case XmlNodeType.None:
                    throw new XmlException("The file ends in the middle of an element.");
            }

            reader.Read();
        }
    }

    /// <summary>
    /// Reads the text of the element the reader is on, and leaves the reader after it.
    /// </summary>
    /// <param name="reader">The reader, on an element that is not empty.</param>
    /// <param name="left">How many characters may still be kept.</param>
    /// <returns>The text, or <see langword="null"/> when the element holds others.</returns>
    public static string ReadLeaf(XmlReader reader, ref long left)
    {
        var text = string.Empty;
        var isLeaf = true;
        reader.Read();

        while (reader.NodeType != XmlNodeType.EndElement)
        {
            switch (reader.NodeType)
            {
                case XmlNodeType.Element:
                    isLeaf = false;
                    reader.Skip();

                    continue;

                case XmlNodeType.Text or XmlNodeType.CDATA or XmlNodeType.SignificantWhitespace when isLeaf:
                    text += ReadText(reader, ref left);

                    break;

                case XmlNodeType.None:
                    throw new XmlException("The file ends in the middle of an element.");
            }

            reader.Read();
        }

        reader.Read();

        return isLeaf ? text : null;
    }

    private static XElement Start(XmlReader reader, ref long left)
    {
        var element = new XElement(reader.LocalName);
        Keep(reader.LocalName.Length, ref left);

        while (reader.MoveToNextAttribute())
        {
            if (reader.Prefix.Length == 0 && reader.LocalName != "xmlns")
            {
                Keep(reader.Value.Length, ref left);
                element.SetAttributeValue(reader.LocalName, reader.Value);
            }
        }

        reader.MoveToElement();

        return element;
    }

    // In pieces, so a text longer than what may be kept is refused before it is in memory.
    private static string ReadText(XmlReader reader, ref long left)
    {
        var buffer = ArrayPool<char>.Shared.Rent(BufferLength);

        try
        {
            var read = reader.ReadValueChunk(buffer, 0, BufferLength);
            Keep(read, ref left);
            var text = new string(buffer, 0, read);

            // Most texts fit in one piece.
            if ((read = reader.ReadValueChunk(buffer, 0, BufferLength)) == 0)
            {
                return text;
            }

            var longer = new StringBuilder(text, BufferLength * 2);

            while (read > 0)
            {
                Keep(read, ref left);
                longer.Append(buffer, 0, read);
                read = reader.ReadValueChunk(buffer, 0, BufferLength);
            }

            return longer.ToString();
        }
        finally
        {
            ArrayPool<char>.Shared.Return(buffer);
        }
    }

    private static void Keep(int characters, ref long left)
    {
        left -= characters;

        if (left < 0)
        {
            throw new XmlException("The file keeps more characters than a backup may.");
        }
    }
}
