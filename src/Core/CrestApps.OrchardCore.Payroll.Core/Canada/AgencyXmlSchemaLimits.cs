using System.Xml;
using System.Xml.Linq;

namespace CrestApps.OrchardCore.Payroll.Core.Canada;

/// <summary>
/// How large an agency's schema may be. A small file can describe a huge one (groups made of groups), which would keep
/// the site busy for minutes each time a file is checked, so what the files describe is counted before they are used.
/// </summary>
internal static class AgencyXmlSchemaLimits
{
    /// <summary>The most files of one schema.</summary>
    public const int Files = 30;

    /// <summary>The most characters of one file.</summary>
    public const int FileCharacters = 2 * 1024 * 1024;

    /// <summary>The most characters of all the files.</summary>
    public const int Characters = 8 * 1024 * 1024;

    // The time to prepare a type grows with the square of its elements: 2,000 take a third of a second.
    private const int ElementsOfType = 2_000;
    private const int Elements = 50_000;
    private const int Depth = 100;

    /// <summary>
    /// Says why files are too large.
    /// </summary>
    /// <param name="files">The files.</param>
    /// <returns>The reason, or <see langword="null"/> when they aren't, or can't be read.</returns>
    public static string Problem(IReadOnlyList<AgencyXmlSchemaFile> files)
    {
        if (files.Count > Files || files.Any(file => file.Content?.Length > FileCharacters) || files.Sum(file => (long)(file.Content?.Length ?? 0)) > Characters)
        {
            return $"A schema has at most {Files} files, each up to 2 MB and 8 MB together.";
        }

        var documents = new List<XDocument>();

        foreach (var file in files)
        {
            try
            {
                using var reader = XmlReader.Create(new StringReader(file.Content ?? string.Empty), new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null });

                documents.Add(XDocument.Load(reader));
            }
            catch (XmlException)
            {
                // What is wrong with it is reported when it is read as a schema.
                return null;
            }
        }

        var counter = new Counter(documents);
        var total = 0L;

        foreach (var type in documents.SelectMany(document => document.Descendants(Name("complexType"))))
        {
            var count = counter.Count(type, 0);

            total += count;

            if (count > ElementsOfType || total > Elements)
            {
                return $"The schema describes more elements than this site checks a file against ({ElementsOfType} in a type, {Elements} in all).";
            }
        }

        return null;
    }

    private static XName Name(string local)
        => XName.Get(local, System.Xml.Schema.XmlSchema.Namespace);

    /// <summary>
    /// Counts the elements a type has once its groups and the types it extends are put in.
    /// </summary>
    private sealed class Counter
    {
        private readonly ILookup<string, XElement> _named;
        private readonly Dictionary<XElement, int> _counted = [];

        public Counter(IEnumerable<XDocument> documents)
        {
            _named = documents
                .SelectMany(document => document.Descendants().Where(element => element.Attribute("name") is not null && (element.Name == Name("group") || element.Name == Name("complexType"))))
                .ToLookup(element => element.Name.LocalName + ":" + element.Attribute("name").Value, StringComparer.Ordinal);
        }

        public int Count(XElement parent, int depth)
        {
            // Too deep, or a group within itself: counted as too many.
            if (depth > Depth)
            {
                return ElementsOfType + 1;
            }

            if (_counted.TryGetValue(parent, out var known))
            {
                return known;
            }

            var count = Named("complexType", parent.Name == Name("extension") ? parent.Attribute("base")?.Value : null, depth);

            foreach (var child in parent.Elements())
            {
                if (count > ElementsOfType)
                {
                    break;
                }

                count += child.Name.LocalName switch
                {
                    "element" or "any" => 1,
                    "group" => Named("group", child.Attribute("ref")?.Value, depth),
                    "sequence" or "choice" or "all" or "complexContent" or "extension" or "restriction" => Count(child, depth + 1),
                    _ => 0,
                };
            }

            return _counted[parent] = Math.Min(count, ElementsOfType + 1);
        }

        private int Named(string kind, string name, int depth)
            => string.IsNullOrEmpty(name) ? 0 : _named[kind + ":" + name[(name.IndexOf(':', StringComparison.Ordinal) + 1)..]].Select(element => Count(element, depth + 1)).DefaultIfEmpty().Max();
    }
}
