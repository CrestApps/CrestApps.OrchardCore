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
