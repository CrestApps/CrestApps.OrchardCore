using OrchardCore.Data.Documents;

namespace CrestApps.OrchardCore.Taxation.Core.Models;

/// <summary>
/// The notices sent about income tax rules that end, so each is sent once.
/// </summary>
public sealed class IncomeTaxRulesEndingNotices : Document
{
    /// <summary>
    /// Gets or sets the last day told about, by tax code.
    /// </summary>
    public Dictionary<string, DateOnly> LastDays { get; set; } = new(StringComparer.OrdinalIgnoreCase);
}
