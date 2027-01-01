using CrestApps.OrchardCore.Learning.Surveys.Models;
using YesSql.Indexes;

namespace CrestApps.OrchardCore.Learning.Surveys.Core.Evaluations;

/// <summary>
/// Maps evaluation rules to <see cref="EvaluationRuleIndex"/> rows.
/// </summary>
public sealed class EvaluationRuleIndexProvider : IndexProvider<EvaluationRule>
{
    /// <summary>
    /// Initializes a new instance of the <see cref="EvaluationRuleIndexProvider"/> class.
    /// </summary>
    public EvaluationRuleIndexProvider()
    {
        CollectionName = LearningConstants.CollectionName;
    }

    /// <inheritdoc />
    public override void Describe(DescribeContext<EvaluationRule> context)
    {
        context
            .For<EvaluationRuleIndex>()
            .ExclusiveToDocumentType()
            .SingleRecordPerDocument()
            .Map(rule => new EvaluationRuleIndex
            {
                ItemId = rule.ItemId,
                DisplayText = string.IsNullOrEmpty(rule.DisplayText) ? null : rule.DisplayText[..Math.Min(255, rule.DisplayText.Length)],
                Enabled = rule.Enabled,
            });
    }
}
