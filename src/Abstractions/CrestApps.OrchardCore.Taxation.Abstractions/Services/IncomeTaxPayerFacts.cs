using System.Text.Json.Serialization;
using CrestApps.OrchardCore.Taxation.Models;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.Taxation.Services;

/// <summary>
/// What is known of a payer, for rules that go by its size or its plans.
/// </summary>
public sealed class IncomeTaxPayerFacts
{
    /// <summary>
    /// Gets or sets how many people the payer employs, by jurisdiction; a rule reads its own, else its country's.
    /// </summary>
    public IDictionary<string, int> Employees { get; set; } = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Gets or sets the programs an approved private plan of the payer replaces.
    /// </summary>
    public IList<string> PrivatePlans { get; set; } = [];

    /// <summary>
    /// Gets how many people the payer employs for a jurisdiction, or <see langword="null"/> when it isn't known.
    /// </summary>
    /// <param name="jurisdiction">The jurisdiction.</param>
    /// <returns>The number.</returns>
    public int? EmployeesIn(string jurisdiction)
        => jurisdiction is null || Employees is null
            ? null
            : Employees.TryGetValue(jurisdiction, out var count) || Employees.TryGetValue(jurisdiction.Split('-')[0], out count) ? count : null;
}
