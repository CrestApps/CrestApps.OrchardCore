using CrestApps.Core.Data.YesSql.Indexes;

namespace CrestApps.OrchardCore.Learning.Surveys.Core.Evaluations;

/// <summary>
/// Indexes evaluation rules.
/// </summary>
public sealed class EvaluationRuleIndex : CatalogItemIndex
{
    /// <summary>
    /// Gets or sets the rule's name.
    /// </summary>
    public string DisplayText { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the rule asks anyone.
    /// </summary>
    public bool Enabled { get; set; }
}
