using System.Xml;
using System.Xml.Schema;
using OrchardCore.Entities;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.Payroll.Core.Canada;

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
