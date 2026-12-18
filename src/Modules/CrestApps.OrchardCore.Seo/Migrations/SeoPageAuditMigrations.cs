using CrestApps.OrchardCore.Seo.Indexes;
using OrchardCore.Data.Migration;
using YesSql.Sql;

namespace CrestApps.OrchardCore.Seo.Migrations;

/// <summary>
/// Creates the index tables of the page audits.
/// </summary>
internal sealed class SeoPageAuditMigrations : DataMigration
{
    /// <summary>
    /// Creates the tables.
    /// </summary>
    /// <returns>The version of the migration.</returns>
    public async Task<int> CreateAsync()
    {
        await SchemaBuilder.CreateMapIndexTableAsync<SeoPageAuditIndex>(table => table
            .Column<string>(nameof(SeoPageAuditIndex.ContentItemId), column => column.WithLength(26))
            .Column<string>(nameof(SeoPageAuditIndex.ContentType), column => column.WithLength(255))
            .Column<string>(nameof(SeoPageAuditIndex.Culture), column => column.Nullable().WithLength(16))
            .Column<string>(nameof(SeoPageAuditIndex.DisplayText), column => column.Nullable().WithLength(SeoPageAuditIndex.DisplayTextLength))
            .Column<string>(nameof(SeoPageAuditIndex.TitleHash), column => column.Nullable().WithLength(SeoAuditHashes.Length))
            .Column<string>(nameof(SeoPageAuditIndex.DescriptionHash), column => column.Nullable().WithLength(SeoAuditHashes.Length))
            .Column<int>(nameof(SeoPageAuditIndex.SeoScore), column => column.Nullable())
            .Column<int>(nameof(SeoPageAuditIndex.AeoScore), column => column.Nullable())
            .Column<int>(nameof(SeoPageAuditIndex.GeoScore), column => column.Nullable())
            .Column<int>(nameof(SeoPageAuditIndex.AioScore), column => column.Nullable())
            .Column<int>(nameof(SeoPageAuditIndex.LlmoScore), column => column.Nullable())
            .Column<int>(nameof(SeoPageAuditIndex.Failed))
            .Column<int>(nameof(SeoPageAuditIndex.Warnings))
            .Column<DateTime>(nameof(SeoPageAuditIndex.AuditedUtc), column => column.Nullable())
            .Column<bool>(nameof(SeoPageAuditIndex.NeedsAudit))
        );

        await SchemaBuilder.AlterIndexTableAsync<SeoPageAuditIndex>(table => table
            .CreateIndex("IDX_SeoPageAuditIndex_ContentItemId", "DocumentId", nameof(SeoPageAuditIndex.ContentItemId))
        );

        await SchemaBuilder.AlterIndexTableAsync<SeoPageAuditIndex>(table => table
            .CreateIndex("IDX_SeoPageAuditIndex_NeedsAudit", "DocumentId", nameof(SeoPageAuditIndex.NeedsAudit), nameof(SeoPageAuditIndex.AuditedUtc))
        );

        await SchemaBuilder.AlterIndexTableAsync<SeoPageAuditIndex>(table => table
            .CreateIndex("IDX_SeoPageAuditIndex_TitleHash", "DocumentId", nameof(SeoPageAuditIndex.TitleHash))
        );

        await SchemaBuilder.CreateMapIndexTableAsync<SeoPageAuditIssueIndex>(table => table
            .Column<string>(nameof(SeoPageAuditIssueIndex.ContentItemId), column => column.WithLength(26))
            .Column<string>(nameof(SeoPageAuditIssueIndex.CheckId), column => column.WithLength(100))
            .Column<bool>(nameof(SeoPageAuditIssueIndex.Failed))
            .Column<int>(nameof(SeoPageAuditIssueIndex.Severity))
        );

        await SchemaBuilder.AlterIndexTableAsync<SeoPageAuditIssueIndex>(table => table
            .CreateIndex("IDX_SeoPageAuditIssueIndex_CheckId", "DocumentId", nameof(SeoPageAuditIssueIndex.CheckId))
        );

        return 1;
    }
}
