using System.Text.Json.Serialization;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.Records;

/// <summary>
/// A kind of record link and its inverse, such as <c>Problem</c> (the linked record is the problem behind this one)
/// and <c>Incident</c> (the linked record is an incident of this one). A kind that reads the same both ways, such as
/// <c>Related</c>, is its own inverse. Kinds are open strings the modules that make links register with
/// <see cref="RecordsServiceCollectionExtensions.AddRecordLinkKind"/>; they are stored on every link, so they never
/// change.
/// </summary>
public sealed class RecordLinkKind
{
    /// <summary>
    /// Gets or sets the kind, as stored.
    /// </summary>
    public string Kind { get; set; }

    /// <summary>
    /// Gets or sets the kind the link has when it is read from the other record.
    /// </summary>
    public string InverseKind { get; set; }

    /// <summary>
    /// Gets or sets what people see, such as "Problem".
    /// </summary>
    [JsonIgnore]
    public LocalizationSource DisplayName { get; set; }

    /// <summary>
    /// Gets or sets whether the kind was registered only as the inverse of another one, so registering it on its own
    /// replaces it.
    /// </summary>
    public bool IsInverseOnly { get; set; }
}
