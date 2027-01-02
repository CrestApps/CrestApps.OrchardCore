using YesSql.Sql;

namespace CrestApps.OrchardCore.Projects.Core.Indexes;

/// <summary>
/// Creates the index tables of Projects.
/// </summary>
public static class ProjectsIndexSchema
{
    /// <summary>
    /// Creates the project, member, task, type, template and change order tables.
    /// </summary>
    /// <param name="schemaBuilder">The schema builder.</param>
    /// <returns>A task.</returns>
    public static async Task CreateAsync(ISchemaBuilder schemaBuilder)
    {
        ArgumentNullException.ThrowIfNull(schemaBuilder);

        const string collection = ProjectsConstants.CollectionName;

        await schemaBuilder.CreateMapIndexTableAsync<ProjectIndex>(table => table
            .Column<string>("ItemId", column => column.WithLength(26))
            .Column<string>("Number", column => column.Nullable().WithLength(50))
            .Column<string>("Name", column => column.Nullable().WithLength(255))
            .Column<string>("AccountId", column => column.Nullable().WithLength(26))
            .Column<string>("Status", column => column.Nullable().WithLength(20))
            .Column<string>("ManagerUserId", column => column.Nullable().WithLength(26))
            .Column<string>("TypeId", column => column.Nullable().WithLength(26))
            .Column<string>("AgreementId", column => column.Nullable().WithLength(26))
            .Column<string>("EstimateId", column => column.Nullable().WithLength(26))
            .Column<DateTime>("StartDate")
            .Column<DateTime?>("TargetEndDate", column => column.Nullable())
            .Column<DateTime>("CreatedUtc"),
            collection: collection);

        await schemaBuilder.AlterIndexTableAsync<ProjectIndex>(table =>
        {
            table.CreateIndex("IDX_ProjectIndex_ItemId", "ItemId");
            table.CreateIndex("IDX_ProjectIndex_Number", "Number");
            table.CreateIndex("IDX_ProjectIndex_Status", "Status", "CreatedUtc");
            table.CreateIndex("IDX_ProjectIndex_Account", "AccountId", "Status");
            table.CreateIndex("IDX_ProjectIndex_Manager", "ManagerUserId", "Status");
            table.CreateIndex("IDX_ProjectIndex_Agreement", "AgreementId");
            table.CreateIndex("IDX_ProjectIndex_Estimate", "EstimateId");
            table.CreateIndex("IDX_ProjectIndex_TypeId", "TypeId");
        }, collection: collection);

        await schemaBuilder.CreateMapIndexTableAsync<ProjectMemberIndex>(table => table
            .Column<string>("ProjectId", column => column.WithLength(26))
            .Column<string>("UserId", column => column.WithLength(26)),
            collection: collection);

        await schemaBuilder.AlterIndexTableAsync<ProjectMemberIndex>(table =>
        {
            table.CreateIndex("IDX_ProjectMemberIndex_User", "UserId", "ProjectId");
            table.CreateIndex("IDX_ProjectMemberIndex_Project", "ProjectId");
        }, collection: collection);

        await schemaBuilder.CreateMapIndexTableAsync<ProjectTaskIndex>(table => table
            .Column<string>("ItemId", column => column.WithLength(26))
            .Column<string>("ProjectId", column => column.Nullable().WithLength(26))
            .Column<string>("PhaseId", column => column.Nullable().WithLength(26))
            .Column<string>("Number", column => column.Nullable().WithLength(50))
            .Column<string>("Title", column => column.Nullable().WithLength(255))
            .Column<string>("Status", column => column.Nullable().WithLength(20))
            .Column<string>("AssigneeUserId", column => column.Nullable().WithLength(26))
            .Column<string>("WorkRoleId", column => column.Nullable().WithLength(26))
            .Column<bool>("IsMilestone", column => column.WithDefault(false))
            .Column<int>("SortOrder", column => column.WithDefault(0))
            .Column<DateTime?>("StartUtc", column => column.Nullable())
            .Column<DateTime?>("FinishUtc", column => column.Nullable()),
            collection: collection);

        await schemaBuilder.AlterIndexTableAsync<ProjectTaskIndex>(table =>
        {
            table.CreateIndex("IDX_ProjectTaskIndex_ItemId", "ItemId");
            table.CreateIndex("IDX_ProjectTaskIndex_Project", "ProjectId", "SortOrder");
            table.CreateIndex("IDX_ProjectTaskIndex_Status", "ProjectId", "Status");
            table.CreateIndex("IDX_ProjectTaskIndex_Assignee", "AssigneeUserId", "Status");
            table.CreateIndex("IDX_ProjectTaskIndex_Phase", "PhaseId");
            table.CreateIndex("IDX_ProjectTaskIndex_WorkRole", "WorkRoleId");
            table.CreateIndex("IDX_ProjectTaskIndex_Start", "StartUtc", "FinishUtc");
        }, collection: collection);

        await schemaBuilder.CreateMapIndexTableAsync<ProjectTypeIndex>(table => table
            .Column<string>("ItemId", column => column.WithLength(26))
            .Column<string>("Name", column => column.Nullable().WithLength(255))
            .Column<bool>("Active", column => column.WithDefault(true)),
            collection: collection);

        await schemaBuilder.AlterIndexTableAsync<ProjectTypeIndex>(table =>
        {
            table.CreateIndex("IDX_ProjectTypeIndex_ItemId", "ItemId");
            table.CreateIndex("IDX_ProjectTypeIndex_Name", "Active", "Name");
        }, collection: collection);

        await schemaBuilder.CreateMapIndexTableAsync<ProjectTemplateIndex>(table => table
            .Column<string>("ItemId", column => column.WithLength(26))
            .Column<string>("Name", column => column.Nullable().WithLength(255))
            .Column<string>("TypeId", column => column.Nullable().WithLength(26))
            .Column<bool>("Active", column => column.WithDefault(true)),
            collection: collection);

        await schemaBuilder.AlterIndexTableAsync<ProjectTemplateIndex>(table =>
        {
            table.CreateIndex("IDX_ProjectTemplateIndex_ItemId", "ItemId");
            table.CreateIndex("IDX_ProjectTemplateIndex_Name", "Active", "Name");
            table.CreateIndex("IDX_ProjectTemplateIndex_TypeId", "TypeId");
        }, collection: collection);

        await schemaBuilder.CreateMapIndexTableAsync<ChangeOrderIndex>(table => table
            .Column<string>("ItemId", column => column.WithLength(26))
            .Column<string>("ProjectId", column => column.Nullable().WithLength(26))
            .Column<string>("Number", column => column.Nullable().WithLength(50))
            .Column<string>("Status", column => column.Nullable().WithLength(20))
            .Column<DateTime>("CreatedUtc"),
            collection: collection);

        await schemaBuilder.AlterIndexTableAsync<ChangeOrderIndex>(table =>
        {
            table.CreateIndex("IDX_ChangeOrderIndex_ItemId", "ItemId");
            table.CreateIndex("IDX_ChangeOrderIndex_Project", "ProjectId", "CreatedUtc");
            table.CreateIndex("IDX_ChangeOrderIndex_Status", "Status");
        }, collection: collection);
    }
}
