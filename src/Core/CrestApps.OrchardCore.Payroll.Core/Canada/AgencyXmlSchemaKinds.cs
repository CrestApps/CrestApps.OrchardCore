using System.Xml;
using System.Xml.Schema;
using OrchardCore.Entities;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.Payroll.Core.Canada;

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
