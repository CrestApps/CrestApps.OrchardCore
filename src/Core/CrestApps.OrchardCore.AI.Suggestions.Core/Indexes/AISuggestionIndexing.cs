using YesSql.Sql;

namespace CrestApps.OrchardCore.AI.Suggestions.Core.Indexes;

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
