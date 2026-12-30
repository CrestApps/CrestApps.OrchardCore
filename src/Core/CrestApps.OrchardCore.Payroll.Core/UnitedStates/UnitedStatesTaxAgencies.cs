using System.Text.Json;
using System.Text.Json.Serialization;
using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.Payroll.Services;

namespace CrestApps.OrchardCore.Payroll.Core.UnitedStates;

/// <summary>
/// The agencies of the United States and their deposit rules, read from the data that ships with the module. Each names
/// the official document it comes from.
/// </summary>
public sealed class UnitedStatesTaxAgencies : ITaxAgencyProvider
{
    private static readonly JsonSerializerOptions _json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() },
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
    };

    private static readonly Lazy<IReadOnlyList<TaxAgency>> _agencies = new(Read);

    /// <inheritdoc />
    public IReadOnlyList<TaxAgency> List()
        => _agencies.Value;

    private static List<TaxAgency> Read()
    {
        using var stream = typeof(UnitedStatesTaxAgencies).Assembly.GetManifestResourceStream("CrestApps.OrchardCore.Payroll.Core.UnitedStates.tax-agencies.json");

        return JsonSerializer.Deserialize<List<TaxAgency>>(stream, _json);
    }
}
