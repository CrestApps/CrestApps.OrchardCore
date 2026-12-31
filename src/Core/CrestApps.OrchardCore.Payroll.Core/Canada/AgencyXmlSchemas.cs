using System.Xml;
using System.Xml.Schema;
using OrchardCore.Entities;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.Payroll.Core.Canada;

/// <summary>
/// Checks XML against the schema files of an agency.
/// </summary>
public static class AgencyXmlSchemas
{
    private const int MostErrors = 20;

    /// <summary>
    /// Checks that files are schemas that work together.
    /// </summary>
    /// <param name="files">The files.</param>
    /// <returns>What is wrong with them; nothing when they work.</returns>
    public static IReadOnlyList<string> Problems(IReadOnlyList<AgencyXmlSchemaFile> files)
    {
        ArgumentNullException.ThrowIfNull(files);

        return Compile(files).Errors;
    }

    /// <summary>
    /// Checks XML against schema files.
    /// </summary>
    /// <param name="xml">The XML.</param>
    /// <param name="files">The files.</param>
    /// <returns>What doesn't follow the schema; nothing when all of it does.</returns>
    public static IReadOnlyList<string> Check(string xml, IReadOnlyList<AgencyXmlSchemaFile> files)
    {
        ArgumentException.ThrowIfNullOrEmpty(xml);
        ArgumentNullException.ThrowIfNull(files);

        var (schemas, errors) = Compile(files);

        if (errors.Count > 0)
        {
            return errors;
        }

        // Without the root's own declaration every element would only be a warning, so a file of another kind would pass.
        var settings = Settings(null);

        settings.ValidationType = ValidationType.Schema;
        settings.ValidationFlags |= XmlSchemaValidationFlags.ReportValidationWarnings;
        settings.Schemas = schemas;
        settings.ValidationEventHandler += (_, problem) =>
        {
            if (errors.Count < MostErrors)
            {
                errors.Add(problem.Message);
            }
        };

        using var reader = XmlReader.Create(new StringReader(xml), settings);

        while (reader.Read())
        {
        }

        return errors;
    }

    private static (XmlSchemaSet Schemas, List<string> Errors) Compile(IReadOnlyList<AgencyXmlSchemaFile> files)
    {
        var errors = new List<string>();
        var resolver = new GivenFiles(files);
        var schemas = new XmlSchemaSet { XmlResolver = resolver };

        schemas.ValidationEventHandler += (_, problem) => errors.Add(problem.Message);

        if (files.Count == 0)
        {
            errors.Add("There is no schema file.");
        }

        if (AgencyXmlSchemaLimits.Problem(files) is { } problem)
        {
            errors.Add(problem);

            return (schemas, errors);
        }

        // The files no other one includes or imports are where an agency's schema starts; each brings in the rest.
        var named = files.ToDictionary(file => file, IncludedBy);
        var roots = files.Where(file => !files.Any(other => other != file && named[other].Contains(file.Name))).ToList();

        if (files.Count > 0 && roots.Count == 0)
        {
            errors.Add("Every schema file is included by another one, so none of them is where the schema starts.");
        }

        foreach (var file in roots)
        {
            try
            {
                using var reader = XmlReader.Create(new StringReader(file.Content ?? string.Empty), Settings(resolver), GivenFiles.UriOf(file.Name).ToString());

                schemas.Add(null, reader);
            }
            catch (Exception exception) when (exception is XmlException or XmlSchemaException)
            {
                errors.Add($"{file.Name}: {exception.Message}");
            }
        }

        if (errors.Count == 0)
        {
            try
            {
                schemas.Compile();
            }
            catch (XmlSchemaException exception)
            {
                errors.Add(exception.Message);
            }
        }

        return (schemas, errors);
    }

    // The names of the files a schema includes, imports or redefines. One that can't be read names none, and is reported when
    // it is added.
    private static HashSet<string> IncludedBy(AgencyXmlSchemaFile file)
    {
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        try
        {
            using var reader = XmlReader.Create(new StringReader(file.Content ?? string.Empty), Settings(null));

            while (reader.Read())
            {
                if (reader.NodeType == XmlNodeType.Element && reader.NamespaceURI == XmlSchema.Namespace
                    && reader.LocalName is "include" or "import" or "redefine"
                    && reader.GetAttribute("schemaLocation") is { Length: > 0 } location)
                {
                    names.Add(location.Split('/', '\\')[^1]);
                }
            }
        }
        catch (XmlException)
        {
            names.Clear();
        }

        return names;
    }

    private static XmlReaderSettings Settings(XmlResolver resolver)
        => new() { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = resolver };

    /// <summary>
    /// Finds an included schema among the files given, and nowhere else.
    /// </summary>
    private sealed class GivenFiles : XmlResolver
    {
        private readonly IReadOnlyList<AgencyXmlSchemaFile> _files;

        public GivenFiles(IReadOnlyList<AgencyXmlSchemaFile> files)
        {
            _files = files;
        }

        public static Uri UriOf(string name)
            => new("schema:///" + Uri.EscapeDataString(Path.GetFileName(name ?? string.Empty)));

        public override Uri ResolveUri(Uri baseUri, string relativeUri)
            => UriOf(relativeUri?.Split('/', '\\')[^1]);

        public override object GetEntity(Uri absoluteUri, string role, Type ofObjectToReturn)
        {
            var name = Uri.UnescapeDataString(absoluteUri.AbsolutePath.TrimStart('/'));
            var file = _files.FirstOrDefault(candidate => string.Equals(candidate.Name, name, StringComparison.OrdinalIgnoreCase))
                ?? throw new XmlSchemaException($"The schema includes {name}, which wasn't given.");

            return new MemoryStream(System.Text.Encoding.UTF8.GetBytes(StripDeclaration(file.Content)));
        }

        // The text is written as UTF-8 here, whatever its declaration said.
        private static string StripDeclaration(string content)
            => content is not null && content.TrimStart('\uFEFF').StartsWith("<?xml", StringComparison.Ordinal) && content.IndexOf("?>", StringComparison.Ordinal) is > 0 and var end ? content[(end + 2)..] : content ?? string.Empty;
    }
}
