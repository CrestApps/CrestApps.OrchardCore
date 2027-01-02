using CrestApps.OrchardCore.Learning.Surveys.Core.Evaluations;
using OrchardCore.Data.Migration;
using YesSql.Sql;

namespace CrestApps.OrchardCore.Learning.Surveys.Migrations;

/// <summary>
/// Creates the index table of the evaluation rules.
/// </summary>
internal sealed class EvaluationRuleIndexMigrations : DataMigration
{
    /// <summary>
    /// Creates the index table.
    /// </summary>
    /// <returns>The migration version.</returns>
    public async Task<int> CreateAsync()
    {
        await SchemaBuilder.CreateMapIndexTableAsync<EvaluationRuleIndex>(table => table
            .Column<string>("ItemId", column => column.WithLength(26))
            .Column<string>("DisplayText", column => column.Nullable().WithLength(255))
            .Column<bool>("Enabled"),
            collection: LearningConstants.CollectionName);

        await SchemaBuilder.AlterIndexTableAsync<EvaluationRuleIndex>(table => table
            .CreateIndex(
                "IDX_EvaluationRuleIndex_ItemId",
                "ItemId",
                "DocumentId"),
            collection: LearningConstants.CollectionName);

        return 1;
    }
}
