using CrestApps.OrchardCore.Surveys.Models;
using YesSql.Indexes;

namespace CrestApps.OrchardCore.Surveys.Core.Indexes;

/// <summary>
/// Maps a <see cref="BankQuestion"/> to one <see cref="BankQuestionTagIndex"/> row per tag.
/// </summary>
public sealed class BankQuestionTagIndexProvider : IndexProvider<BankQuestion>
{
    /// <summary>
    /// Initializes a new instance of the <see cref="BankQuestionTagIndexProvider"/> class.
    /// </summary>
    public BankQuestionTagIndexProvider()
    {
        CollectionName = SurveysConstants.CollectionName;
    }

    /// <inheritdoc />
    public override void Describe(DescribeContext<BankQuestion> context)
        => context.For<BankQuestionTagIndex>()
            .ExclusiveToDocumentType()
            .Map(item => (item.Tags ?? [])
                .Select(Normalize)
                .Where(tag => tag.Length > 0)
                .Distinct(StringComparer.Ordinal)
                .Select(tag => new BankQuestionTagIndex
                {
                    BankQuestionId = item.ItemId,
                    BankId = item.BankId,
                    Tag = tag,
                    Retired = item.Retired,
                }));

    /// <summary>
    /// Gets a bank question tag as the index holds it and as queries look for it: one line of text, trimmed, lower-cased
    /// and cut to <see cref="SurveyTagIndexProvider.MaxTagLength"/> characters, so tags match without regard to case on
    /// every database. The question keeps its tags as typed.
    /// </summary>
    /// <param name="tag">The tag.</param>
    /// <returns>The tag as indexed, or an empty string.</returns>
    public static string Normalize(string tag)
        => SurveyTagIndexProvider.Normalize(tag).ToLowerInvariant();
}
