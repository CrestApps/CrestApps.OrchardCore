using CrestApps.OrchardCore.AI.Suggestions.Models;
using YesSql.Indexes;

namespace CrestApps.OrchardCore.AI.Suggestions.Core.Indexes;

/// <summary>
/// Maps <see cref="AISuggestion"/> to <see cref="AISuggestionIndex"/>.
/// </summary>
public sealed class AISuggestionIndexProvider : IndexProvider<AISuggestion>
{
    /// <summary>
    /// Initializes a new instance of the <see cref="AISuggestionIndexProvider"/> class.
    /// </summary>
    public AISuggestionIndexProvider()
    {
        CollectionName = AISuggestionsConstants.CollectionName;
    }

    /// <inheritdoc/>
    public override void Describe(DescribeContext<AISuggestion> context)
        => context.For<AISuggestionIndex>()
            .ExclusiveToDocumentType()
            .SingleRecordPerDocument()
            .Map(suggestion => new AISuggestionIndex
            {
                ItemId = suggestion.ItemId,
                Kind = AISuggestionIndexing.Cut(suggestion.Kind, AISuggestionIndexing.ShortLength),
                SubjectKind = suggestion.Subject.IsEmpty ? null : AISuggestionIndexing.Cut(suggestion.Subject.Kind, AISuggestionIndexing.ShortLength),
                SubjectId = suggestion.Subject.IsEmpty ? null : AISuggestionIndexing.Cut(suggestion.Subject.Id, AISuggestionIndexing.ForeignIdLength),
                UserId = AISuggestionIndexing.Cut(suggestion.UserId, AISuggestionIndexing.ForeignIdLength),
                Status = suggestion.Status.ToString(),
                Model = AISuggestionIndexing.Cut(suggestion.Model, AISuggestionIndexing.ShortLength),
                Confidence = suggestion.Confidence,
                CreatedUtc = suggestion.CreatedUtc,
                DecidedUtc = suggestion.DecidedUtc,
            });
}
