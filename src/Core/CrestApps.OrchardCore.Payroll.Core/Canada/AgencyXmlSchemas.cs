using System.Xml;
using System.Xml.Schema;
using OrchardCore.Entities;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.Payroll.Core.Canada;

/// <summary>
/// The schema files (XSD) of the Canadian agencies a site was given, kept in its settings. The agencies publish them on
/// their own sites; none ships here. A file made for an agency is checked against its schema when it is present.
/// </summary>
public sealed class AgencyXmlSchemaSettings
{
    /// <summary>
    /// Gets or sets the schemas, by the kind of file they are for (<see cref="AgencyXmlSchemaKinds"/>).
    /// </summary>
    public Dictionary<string, List<AgencyXmlSchemaFile>> Schemas { get; set; } = new(StringComparer.OrdinalIgnoreCase);
}

/// <summary>
/// One schema file.
/// </summary>
public sealed class AgencyXmlSchemaFile
{
    /// <summary>Gets or sets the file's name, which another file includes it by.</summary>
    public string Name { get; set; }

    /// <summary>Gets or sets its text.</summary>
    public string Content { get; set; }
}

/// <summary>
/// The kinds of files with an agency's schema.
/// </summary>
public static class AgencyXmlSchemaKinds
{
    /// <summary>The payroll extract of records of employment, for ROE Web.</summary>
    public const string RecordOfEmployment = "ROE";

    /// <summary>The CRA's T4 return with its T619 record.</summary>
    public const string T4 = "T4";
}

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

        var included = files.SelectMany(file => files.Where(other => other != file && other.Content?.Contains(file.Name, StringComparison.OrdinalIgnoreCase) == true).Select(_ => file)).ToHashSet();

        foreach (var file in files.Where(file => !included.Contains(file)))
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

/// <summary>
/// Keeps the agencies' schema files in the site's settings and checks files against them.
/// </summary>
public interface IAgencyXmlSchemaService
{
    /// <summary>
    /// Gets the schema files of a kind.
    /// </summary>
    /// <param name="kind">The kind (<see cref="AgencyXmlSchemaKinds"/>).</param>
    /// <returns>The files; none when the site wasn't given any.</returns>
    Task<IReadOnlyList<AgencyXmlSchemaFile>> GetAsync(string kind);

    /// <summary>
    /// Keeps the schema files of a kind in place of the ones before.
    /// </summary>
    /// <param name="kind">The kind.</param>
    /// <param name="files">The files, or none to remove them.</param>
    /// <returns>What is wrong with them, in which case nothing is kept.</returns>
    Task<IReadOnlyList<string>> SetAsync(string kind, IReadOnlyList<AgencyXmlSchemaFile> files);

    /// <summary>
    /// Checks a file against the schema of its kind.
    /// </summary>
    /// <param name="kind">The kind.</param>
    /// <param name="xml">The file.</param>
    /// <returns>What doesn't follow the schema, or <see langword="null"/> when the site has no schema to check with.</returns>
    Task<IReadOnlyList<string>> CheckAsync(string kind, string xml);
}

/// <summary>
/// The default <see cref="IAgencyXmlSchemaService"/>.
/// </summary>
public sealed class AgencyXmlSchemaService : IAgencyXmlSchemaService
{
    private readonly ISiteService _siteService;

    /// <summary>
    /// Initializes a new instance of the <see cref="AgencyXmlSchemaService"/> class.
    /// </summary>
    /// <param name="siteService">The site service.</param>
    public AgencyXmlSchemaService(ISiteService siteService)
    {
        _siteService = siteService;
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<AgencyXmlSchemaFile>> GetAsync(string kind)
        => (await _siteService.GetSettingsAsync<AgencyXmlSchemaSettings>())?.Schemas?.FirstOrDefault(pair => string.Equals(pair.Key, kind, StringComparison.OrdinalIgnoreCase)).Value ?? [];

    /// <inheritdoc />
    public async Task<IReadOnlyList<string>> SetAsync(string kind, IReadOnlyList<AgencyXmlSchemaFile> files)
    {
        ArgumentException.ThrowIfNullOrEmpty(kind);
        ArgumentNullException.ThrowIfNull(files);

        if (files.Count > 0 && AgencyXmlSchemas.Problems(files) is { Count: > 0 } problems)
        {
            return problems;
        }

        var site = await _siteService.LoadSiteSettingsAsync();

        site.Alter<AgencyXmlSchemaSettings>(settings =>
        {
            settings.Schemas = new Dictionary<string, List<AgencyXmlSchemaFile>>(settings.Schemas ?? [], StringComparer.OrdinalIgnoreCase);

            if (files.Count == 0)
            {
                settings.Schemas.Remove(kind);
            }
            else
            {
                settings.Schemas[kind] = [.. files];
            }
        });

        await _siteService.UpdateSiteSettingsAsync(site);

        return [];
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<string>> CheckAsync(string kind, string xml)
        => await GetAsync(kind) is { Count: > 0 } files ? AgencyXmlSchemas.Check(xml, files) : null;
}
