using CrestApps.OrchardCore.Skills.Models;
using YesSql;
using YesSql.Sql;

namespace CrestApps.OrchardCore.Skills.Core.Indexes;

/// <summary>
/// Creates the Skills index tables, for the module's migration and the tests.
/// </summary>
public static class SkillsIndexSchema
{
    /// <summary>
    /// Creates the index tables in the <see cref="SkillsConstants.CollectionName"/> collection.
    /// </summary>
    /// <param name="schemaBuilder">The schema builder.</param>
    /// <returns>A task.</returns>
    public static async Task CreateAsync(ISchemaBuilder schemaBuilder)
    {
        ArgumentNullException.ThrowIfNull(schemaBuilder);

        const string collection = SkillsConstants.CollectionName;

        await schemaBuilder.CreateMapIndexTableAsync<SkillIndex>(table => table
            .Column<string>("ItemId", column => column.WithLength(26))
            .Column<string>("Name", column => column.Nullable().WithLength(255))
            .Column<string>("NormalizedName", column => column.Nullable().WithLength(255))
            .Column<string>("Category", column => column.Nullable().WithLength(255))
            .Column<bool>("Enabled"),
            collection: collection);

        await schemaBuilder.AlterIndexTableAsync<SkillIndex>(table =>
        {
            table.CreateIndex("IDX_SkillIndex_ItemId", "ItemId");
            table.CreateIndex("IDX_SkillIndex_Name", "NormalizedName");
        }, collection: collection);

        await schemaBuilder.CreateMapIndexTableAsync<CertificationIndex>(table => table
            .Column<string>("ItemId", column => column.WithLength(26))
            .Column<string>("Name", column => column.Nullable().WithLength(255))
            .Column<string>("NormalizedName", column => column.Nullable().WithLength(255))
            .Column<bool>("Enabled"),
            collection: collection);

        await schemaBuilder.AlterIndexTableAsync<CertificationIndex>(table =>
        {
            table.CreateIndex("IDX_CertificationIndex_ItemId", "ItemId");
            table.CreateIndex("IDX_CertificationIndex_Name", "NormalizedName");
        }, collection: collection);

        await schemaBuilder.CreateMapIndexTableAsync<SkillAssignmentIndex>(table => table
            .Column<string>("ItemId", column => column.WithLength(26))
            .Column<int>("SubjectKind")
            .Column<string>("SubjectId", column => column.WithLength(50))
            .Column<string>("SkillId", column => column.WithLength(26))
            .Column<int>("Proficiency")
            .Column<int>("EffectiveFrom", column => column.Nullable())
            .Column<int>("EffectiveTo", column => column.Nullable()),
            collection: collection);

        await schemaBuilder.AlterIndexTableAsync<SkillAssignmentIndex>(table =>
        {
            table.CreateIndex("IDX_SkillAssignmentIndex_ItemId", "ItemId");
            table.CreateIndex("IDX_SkillAssignmentIndex_Subject", "SubjectKind", "SubjectId");
            table.CreateIndex("IDX_SkillAssignmentIndex_Skill", "SkillId", "SubjectKind", "Proficiency");
        }, collection: collection);

        await schemaBuilder.CreateMapIndexTableAsync<CertificationRecordIndex>(table => table
            .Column<string>("ItemId", column => column.WithLength(26))
            .Column<int>("SubjectKind")
            .Column<string>("SubjectId", column => column.WithLength(50))
            .Column<string>("SubjectName", column => column.Nullable().WithLength(255))
            .Column<string>("CertificationId", column => column.WithLength(26))
            .Column<string>("Number", column => column.Nullable().WithLength(100))
            .Column<CertificationStatus>("Status")
            .Column<int>("IssuedOn", column => column.Nullable())
            .Column<int>("ExpiresOn", column => column.Nullable()),
            collection: collection);

        await schemaBuilder.AlterIndexTableAsync<CertificationRecordIndex>(table =>
        {
            table.CreateIndex("IDX_CertificationRecordIndex_ItemId", "ItemId");
            table.CreateIndex("IDX_CertificationRecordIndex_Subject", "SubjectKind", "SubjectId");
            table.CreateIndex("IDX_CertificationRecordIndex_Expiry", "Status", "ExpiresOn");
            table.CreateIndex("IDX_CertificationRecordIndex_Certification", "CertificationId", "Status");
        }, collection: collection);

        await AddSubjectKindNameColumnsAsync(schemaBuilder);
        await AddIssuedCertificateColumnsAsync(schemaBuilder);
        await AddRequiredCertificationTablesAsync(schemaBuilder);
        await AddExternalCodeColumnAsync(schemaBuilder);
    }

    /// <summary>
    /// Creates the index tables of required certifications and of the days people came under them.
    /// </summary>
    /// <param name="schemaBuilder">The schema builder.</param>
    /// <returns>A task.</returns>
    public static async Task AddRequiredCertificationTablesAsync(ISchemaBuilder schemaBuilder)
    {
        ArgumentNullException.ThrowIfNull(schemaBuilder);

        const string collection = SkillsConstants.CollectionName;

        await schemaBuilder.CreateMapIndexTableAsync<RequiredCertificationIndex>(table => table
            .Column<string>("ItemId", column => column.WithLength(26))
            .Column<string>("Name", column => column.Nullable().WithLength(255))
            .Column<string>("NormalizedName", column => column.Nullable().WithLength(255))
            .Column<string>("CertificationId", column => column.Nullable().WithLength(26))
            .Column<bool>("Enabled"),
            collection: collection);

        await schemaBuilder.AlterIndexTableAsync<RequiredCertificationIndex>(table =>
        {
            table.CreateIndex("IDX_RequiredCertificationIndex_ItemId", "ItemId");
            table.CreateIndex("IDX_RequiredCertificationIndex_Name", "NormalizedName");
            table.CreateIndex("IDX_RequiredCertificationIndex_Certification", "CertificationId", "Enabled");
        }, collection: collection);

        await schemaBuilder.CreateMapIndexTableAsync<RequiredCertificationCoverageIndex>(table => table
            .Column<string>("ItemId", column => column.WithLength(26))
            .Column<string>("RequirementId", column => column.WithLength(26))
            .Column<string>("UserId", column => column.WithLength(255)),
            collection: collection);

        await schemaBuilder.AlterIndexTableAsync<RequiredCertificationCoverageIndex>(table =>
        {
            table.CreateIndex("IDX_RequiredCertificationCoverageIndex_ItemId", "ItemId");
            table.CreateIndex("IDX_RequiredCertificationCoverageIndex_Person", "RequirementId", "UserId");
        }, collection: collection);
    }

    /// <summary>
    /// Adds the columns of issued certificates to the certification record index: the source and source id that keep
    /// issuing idempotent, and the verification code the public page looks certificates up by.
    /// </summary>
    /// <param name="schemaBuilder">The schema builder.</param>
    /// <returns>A task.</returns>
    public static async Task AddIssuedCertificateColumnsAsync(ISchemaBuilder schemaBuilder)
    {
        ArgumentNullException.ThrowIfNull(schemaBuilder);

        const string collection = SkillsConstants.CollectionName;

        await schemaBuilder.AlterIndexTableAsync<CertificationRecordIndex>(table =>
        {
            table.AddColumn<string>("Source", column => column.Nullable().WithLength(50));
            table.AddColumn<string>("SourceId", column => column.Nullable().WithLength(150));
            table.AddColumn<string>("VerificationCode", column => column.Nullable().WithLength(26));
        }, collection: collection);

        await schemaBuilder.AlterIndexTableAsync<CertificationRecordIndex>(table =>
        {
            table.CreateIndex("IDX_CertificationRecordIndex_Source", "CertificationId", "Source", "SourceId");
            table.CreateIndex("IDX_CertificationRecordIndex_VerificationCode", "VerificationCode");
        }, collection: collection);
    }

    /// <summary>
    /// Adds the <c>SubjectKindName</c> column, the open string kind of the record that holds a skill or certification,
    /// to the assignment and certification record indexes, with the indexes the queries seek through.
    /// </summary>
    /// <param name="schemaBuilder">The schema builder.</param>
    /// <returns>A task.</returns>
    public static async Task AddSubjectKindNameColumnsAsync(ISchemaBuilder schemaBuilder)
    {
        ArgumentNullException.ThrowIfNull(schemaBuilder);

        const string collection = SkillsConstants.CollectionName;

        await schemaBuilder.AlterIndexTableAsync<SkillAssignmentIndex>(table =>
            table.AddColumn<string>("SubjectKindName", column => column.Nullable().WithLength(50)),
            collection: collection);

        await schemaBuilder.AlterIndexTableAsync<SkillAssignmentIndex>(table =>
        {
            table.CreateIndex("IDX_SkillAssignmentIndex_SubjectName", "SubjectKindName", "SubjectId");
            table.CreateIndex("IDX_SkillAssignmentIndex_SkillKind", "SkillId", "SubjectKindName", "Proficiency");
        }, collection: collection);

        await schemaBuilder.AlterIndexTableAsync<CertificationRecordIndex>(table =>
            table.AddColumn<string>("SubjectKindName", column => column.Nullable().WithLength(50)),
            collection: collection);

        await schemaBuilder.AlterIndexTableAsync<CertificationRecordIndex>(table =>
            table.CreateIndex("IDX_CertificationRecordIndex_SubjectName", "SubjectKindName", "SubjectId"),
            collection: collection);
    }

    /// <summary>
    /// Adds the code another system gave a certificate.
    /// </summary>
    /// <param name="schemaBuilder">The schema builder.</param>
    /// <returns>A task.</returns>
    public static async Task AddExternalCodeColumnAsync(ISchemaBuilder schemaBuilder)
    {
        ArgumentNullException.ThrowIfNull(schemaBuilder);

        const string collection = SkillsConstants.CollectionName;

        await schemaBuilder.AlterIndexTableAsync<CertificationRecordIndex>(table =>
            table.AddColumn<string>("ExternalCode", column => column.Nullable().WithLength(SkillsConstants.ExternalCodeLength)),
            collection: collection);

        await schemaBuilder.AlterIndexTableAsync<CertificationRecordIndex>(table =>
            table.CreateIndex("IDX_CertificationRecordIndex_ExternalCode", "ExternalCode"),
            collection: collection);
    }
}
