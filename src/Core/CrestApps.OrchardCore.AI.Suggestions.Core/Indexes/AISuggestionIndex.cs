using CrestApps.Core.Data.YesSql;
using CrestApps.Core.Data.YesSql.Indexes;
using CrestApps.OrchardCore.AI.Suggestions.Models;
using YesSql.Indexes;
using YesSql.Sql;

namespace CrestApps.OrchardCore.AI.Suggestions.Core.Indexes;

/// <summary>
/// Indexes a suggestion by kind, record, user, state and days.
/// </summary>
public sealed class AISuggestionIndex : CatalogItemIndex
{
    /// <summary>Gets or sets the kind.</summary>
    public string Kind { get; set; }

    /// <summary>Gets or sets the kind of the record it is about.</summary>
    public string SubjectKind { get; set; }

    /// <summary>Gets or sets the id of the record it is about.</summary>
    public string SubjectId { get; set; }

    /// <summary>Gets or sets the user the model acted for.</summary>
    public string UserId { get; set; }

    /// <summary>Gets or sets the state.</summary>
    public string Status { get; set; }

    /// <summary>Gets or sets the model.</summary>
    public string Model { get; set; }

    /// <summary>Gets or sets the confidence, from 0 to 1.</summary>
    public decimal? Confidence { get; set; }

    /// <summary>Gets or sets when it was written, in UTC.</summary>
    public DateTime CreatedUtc { get; set; }

    /// <summary>Gets or sets when it was decided, in UTC.</summary>
    public DateTime? DecidedUtc { get; set; }
}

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

/// <summary>
/// The lengths of the suggestion index columns, and the tables.
/// </summary>
public static class AISuggestionIndexing
{
    /// <summary>The length of an id.</summary>
    public const int IdLength = 26;

    /// <summary>The length of a kind, a state or a model.</summary>
    public const int ShortLength = 64;

    /// <summary>The length of an id of another module's record or of a user.</summary>
    public const int ForeignIdLength = 64;

    /// <summary>
    /// Shortens a value to a column's length.
    /// </summary>
    /// <param name="value">The value.</param>
    /// <param name="length">The column's length.</param>
    /// <returns>The value, at most that long.</returns>
    public static string Cut(string value, int length)
        => string.IsNullOrEmpty(value) || value.Length <= length ? value : value[..length];

    /// <summary>
    /// Creates the suggestion index table.
    /// </summary>
    /// <param name="schemaBuilder">The schema builder.</param>
    /// <returns>A task.</returns>
    public static async Task CreateAsync(ISchemaBuilder schemaBuilder)
    {
        ArgumentNullException.ThrowIfNull(schemaBuilder);

        const string collection = AISuggestionsConstants.CollectionName;

        await schemaBuilder.CreateMapIndexTableAsync<AISuggestionIndex>(table => table
            .Column<string>("ItemId", column => column.WithLength(IdLength))
            .Column<string>("Kind", column => column.Nullable().WithLength(ShortLength))
            .Column<string>("SubjectKind", column => column.Nullable().WithLength(ShortLength))
            .Column<string>("SubjectId", column => column.Nullable().WithLength(ForeignIdLength))
            .Column<string>("UserId", column => column.Nullable().WithLength(ForeignIdLength))
            .Column<string>("Status", column => column.Nullable().WithLength(20))
            .Column<string>("Model", column => column.Nullable().WithLength(ShortLength))
            .Column<decimal>("Confidence", column => column.Nullable().WithPrecision(9).WithScale(4))
            .Column<DateTime>("CreatedUtc")
            .Column<DateTime>("DecidedUtc", column => column.Nullable()),
            collection: collection);

        await schemaBuilder.AlterIndexTableAsync<AISuggestionIndex>(table =>
        {
            table.CreateIndex("IDX_AISuggestionIndex_ItemId", "ItemId");
            table.CreateIndex("IDX_AISuggestionIndex_User", "UserId", "Status", "CreatedUtc");
            table.CreateIndex("IDX_AISuggestionIndex_Kind", "Kind", "Status", "CreatedUtc");
            table.CreateIndex("IDX_AISuggestionIndex_Subject", "SubjectKind", "SubjectId", "CreatedUtc");
            table.CreateIndex("IDX_AISuggestionIndex_Created", "CreatedUtc");
        }, collection: collection);
    }
}
