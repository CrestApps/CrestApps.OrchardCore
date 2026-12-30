using System.Xml;
using System.Xml.Schema;
using OrchardCore.Entities;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.Payroll.Core.Canada;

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
    public async Task<IReadOnlyList<AgencyXmlSchemaFile>> GetAsync(string kind, CancellationToken cancellationToken = default)
        => (await _siteService.GetSettingsAsync<AgencyXmlSchemaSettings>())?.Schemas?.FirstOrDefault(pair => string.Equals(pair.Key, kind, StringComparison.OrdinalIgnoreCase)).Value ?? [];

    /// <inheritdoc />
    public async Task<IReadOnlyList<string>> SetAsync(string kind, IReadOnlyList<AgencyXmlSchemaFile> files, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(kind);
        ArgumentNullException.ThrowIfNull(files);

        if (files.Count > 0 && AgencyXmlSchemas.Problems(files) is { Count: > 0 } problems)
        {
            return problems;
        }

        cancellationToken.ThrowIfCancellationRequested();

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
    public async Task<IReadOnlyList<string>> CheckAsync(string kind, string xml, CancellationToken cancellationToken = default)
        => await GetAsync(kind, cancellationToken) is { Count: > 0 } files ? AgencyXmlSchemas.Check(xml, files) : null;
}
