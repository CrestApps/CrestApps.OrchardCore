using System.Text.Json;
using System.Text.Json.Serialization;
using CrestApps.OrchardCore.Consent.Grants;

namespace CrestApps.OrchardCore.Consent.Recipes;

/// <summary>
/// A consent as the <c>ConsentGrants</c> recipe step writes and reads it. The network address isn't exported: it is
/// encrypted with this site's keys.
/// </summary>
internal sealed class ConsentGrantEntry
{
    public static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        PropertyNamingPolicy = null,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Converters = { new JsonStringEnumConverter() },
    };

    public string Channel { get; set; }

    public string Address { get; set; }

    public string ContactKind { get; set; }

    public string ContactId { get; set; }

    public ConsentGrantKind Kind { get; set; }

    public string Basis { get; set; }

    public string[] Purposes { get; set; } = [];

    public string[] Technologies { get; set; } = [];

    public string Seller { get; set; }

    public string Method { get; set; }

    public string Wording { get; set; }

    public string Form { get; set; }

    public string EvidenceLocation { get; set; }

    public DateTime? GivenUtc { get; set; }

    public DateTime? EndsUtc { get; set; }

    public DateTime? RevokedUtc { get; set; }

    public string RevocationReason { get; set; }
}
