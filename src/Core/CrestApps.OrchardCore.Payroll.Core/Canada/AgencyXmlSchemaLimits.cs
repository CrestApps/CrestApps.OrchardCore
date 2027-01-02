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
        private readonly ILookup<(string Kind, XName Name), XElement> _named;
        private readonly ILookup<XName, XName> _substitutes;
        private readonly Dictionary<XName, int> _standIns = [];
        private readonly Dictionary<XElement, int> _counted = [];

        public Counter(IEnumerable<XDocument> documents)
        {
            var all = documents.ToList();

            _named = all
                .SelectMany(document => document.Descendants().Where(element => element.Attribute("name") is not null && (element.Name == Name("group") || element.Name == Name("complexType"))))
                .ToLookup(element => (element.Name.LocalName, NameOf(element)));
            _substitutes = all
                .SelectMany(document => document.Descendants(Name("element")).Where(element => element.Attribute("name") is not null && element.Attribute("substitutionGroup") is not null))
                .ToLookup(element => Resolve(element, element.Attribute("substitutionGroup").Value), NameOf);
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

            var count = Named("complexType", parent, parent.Name == Name("extension") ? parent.Attribute("base")?.Value : null, depth);

            foreach (var child in parent.Elements())
            {
                if (count > ElementsOfType)
                {
                    break;
                }

                count += child.Name.LocalName switch
                {
                    "any" => 1,
                    "element" => child.Attribute("ref")?.Value is { Length: > 0 } reference ? StandIns(Resolve(child, reference), depth) : 1,
                    "group" => Named("group", child, child.Attribute("ref")?.Value, depth),
                    "sequence" or "choice" or "all" or "complexContent" or "extension" or "restriction" => Count(child, depth + 1),
                    _ => 0,
                };
            }

            return _counted[parent] = Math.Min(count, ElementsOfType + 1);
        }

        // An element another file redefines names itself for what it was before: that is not a group within itself.
        private int Named(string kind, XElement from, string name, int depth)
        {
            if (string.IsNullOrEmpty(name))
            {
                return 0;
            }

            var definitions = Definitions(kind, Resolve(from, name))
                .Where(element => element.Parent?.Name != Name("redefine") || !from.Ancestors().Contains(element));

            return definitions.Select(element => Count(element, depth + 1)).DefaultIfEmpty().Max();
        }

        // A file without a namespace takes the one of the file that includes it.
        private IEnumerable<XElement> Definitions(string kind, XName name)
            => _named[(kind, name)] is var found && found.Any()
                ? found
                : name.Namespace == XNamespace.None
                    ? _named.Where(group => group.Key.Kind == kind && group.Key.Name.LocalName == name.LocalName).SelectMany(group => group)
                    : _named[(kind, name.LocalName)];

        // The element a reference names, and every one that may stand in its place.
        private int StandIns(XName name, int depth)
        {
            if (depth > Depth)
            {
                return ElementsOfType + 1;
            }

            if (_standIns.TryGetValue(name, out var known))
            {
                return known;
            }

            var count = 1;

            foreach (var substitute in name.Namespace == XNamespace.None ? _substitutes[name] : _substitutes[name].Concat(_substitutes[name.LocalName]))
            {
                count += StandIns(substitute, depth + 1);

                if (count > ElementsOfType)
                {
                    break;
                }
            }

            return _standIns[name] = Math.Min(count, ElementsOfType + 1);
        }

        private static XName NameOf(XElement element)
            => (XNamespace)(element.Document.Root.Attribute("targetNamespace")?.Value ?? string.Empty) + element.Attribute("name").Value;

        private static XName Resolve(XElement from, string name)
        {
            var colon = name.IndexOf(':', StringComparison.Ordinal);
            var space = colon < 0 ? from.GetDefaultNamespace() : from.GetNamespaceOfPrefix(name[..colon]) ?? XNamespace.None;

            return space + name[(colon + 1)..].Trim();
        }
    }
}
