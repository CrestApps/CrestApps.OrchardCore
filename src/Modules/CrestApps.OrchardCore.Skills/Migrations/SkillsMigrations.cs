using CrestApps.OrchardCore.Skills.Core.Indexes;
using CrestApps.OrchardCore.Skills.Models;
using CrestApps.OrchardCore.Skills.Services;
using CrestApps.OrchardCore.YesSql.Core.Migrations;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using OrchardCore.Data.Migration;
using OrchardCore.Environment.Shell.Scope;
using YesSql;

namespace CrestApps.OrchardCore.Skills.Migrations;

internal sealed class SkillsMigrations : DataMigration
{
    public async Task<int> CreateAsync()
    {
        await SkillsIndexSchema.CreateAsync(SchemaBuilder);

        return 7;
    }

    /// <summary>
    /// Makes the kind of record that holds a skill an open string: adds the <c>SubjectKindName</c> column to the
    /// assignment and certification record indexes. The number column stays, so nothing is dropped.
    /// </summary>
    /// <remarks>
    /// The new column is filled by mapping the stored records again after this step commits, not by a SQL update inside
    /// the migration: a failed statement aborts the whole migration transaction on some databases, and the records'
    /// own reader already understands the number older records hold. A failure is logged and leaves the tenant running;
    /// a record that was not mapped again gets its column the next time it is saved.
    /// </remarks>
    /// <returns>The migration version number.</returns>
    public async Task<int> UpdateFrom1Async()
    {
        await SkillsIndexSchema.AddSubjectKindNameColumnsAsync(SchemaBuilder);

        ShellScope.AddDeferredTask(async scope =>
        {
            var logger = scope.ServiceProvider.GetRequiredService<ILogger<SkillsMigrations>>();

            try
            {
                var session = scope.ServiceProvider.GetRequiredService<ISession>();

                await CatalogIndexBackfill.ReindexAsync<SkillAssignment, SkillAssignmentIndex>(session, SkillsConstants.CollectionName, logger: logger);
                await CatalogIndexBackfill.ReindexAsync<CertificationRecord, CertificationRecordIndex>(session, SkillsConstants.CollectionName, logger: logger);
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "The skill assignments and certification records could not be indexed again by subject kind. Records saved before the upgrade are indexed again when they are next saved.");
            }
        });

        return 2;
    }

    /// <summary>
    /// Workforce workers became staff members with the same ids: records held by a worker are read as held by a staff
    /// member, so they are mapped again to index them under the new kind name.
    /// </summary>
    /// <returns>The migration version number.</returns>
    public static int UpdateFrom2()
    {
        ShellScope.AddDeferredTask(async scope =>
        {
            var logger = scope.ServiceProvider.GetRequiredService<ILogger<SkillsMigrations>>();

            try
            {
                var session = scope.ServiceProvider.GetRequiredService<ISession>();

                await CatalogIndexBackfill.ReindexAsync<SkillAssignment, SkillAssignmentIndex>(session, SkillsConstants.CollectionName, logger: logger);
                await CatalogIndexBackfill.ReindexAsync<CertificationRecord, CertificationRecordIndex>(session, SkillsConstants.CollectionName, logger: logger);
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "The skill assignments and certification records held by workers could not be indexed again as held by staff members. They are indexed again when they are next saved.");
            }
        });

        return 3;
    }

    /// <summary>
    /// Adds the source, source id and verification code columns of certificates the site issues. Certificates saved
    /// before have none of them, so nothing needs indexing again.
    /// </summary>
    /// <returns>The new version.</returns>
    public async Task<int> UpdateFrom3Async()
    {
        await SkillsIndexSchema.AddIssuedCertificateColumnsAsync(SchemaBuilder);

        return 4;
    }

    /// <summary>
    /// Copies of certificates became private attachments: the copies older versions kept as public media library files
    /// are moved into attachments of their certificates, and the public files are deleted, after this step commits.
    /// </summary>
    /// <remarks>
    /// Each certificate is committed on its own before its public file is deleted. A copy that can't be moved (the
    /// Media feature is off, the file is gone, or the attachment policy refuses it) keeps its path and is logged; the
    /// certificate's editor shows the path and asks for the file again.
    /// </remarks>
    /// <returns>The migration version number.</returns>
    public static int UpdateFrom4()
    {
        ShellScope.AddDeferredTask(async scope =>
        {
            var logger = scope.ServiceProvider.GetRequiredService<ILogger<SkillsMigrations>>();

            try
            {
                var moved = await scope.ServiceProvider.GetRequiredService<LegacyCertificateDocumentMover>().MoveAsync();

                if (moved > 0 && logger.IsEnabled(LogLevel.Information))
                {
                    logger.LogInformation("{Count} copies of certificates were moved from the media library into private attachments.", moved);
                }
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "The copies of certificates could not be moved from the media library into private attachments. Attach each copy again on its certificate.");
            }
        });

        return 5;
    }

    /// <summary>
    /// Adds required certifications: the index tables of the requirements and of the days people came under them.
    /// </summary>
    /// <returns>The migration version number.</returns>
    public async Task<int> UpdateFrom5Async()
    {
        await SkillsIndexSchema.AddRequiredCertificationTablesAsync(SchemaBuilder);

        return 6;
    }

    /// <summary>
    /// Adds the column for the code another system gave a certificate. No certificate had one before.
    /// </summary>
    /// <returns>The migration version number.</returns>
    public async Task<int> UpdateFrom6Async()
    {
        await SkillsIndexSchema.AddExternalCodeColumnAsync(SchemaBuilder);

        return 7;
    }
}
