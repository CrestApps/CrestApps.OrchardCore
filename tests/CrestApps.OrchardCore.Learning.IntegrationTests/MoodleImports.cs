using System.Reflection;
using CrestApps.OrchardCore.ContentTransfer;
using CrestApps.OrchardCore.ContentTransfer.BackgroundTasks;
using CrestApps.OrchardCore.ContentTransfer.Indexes;
using CrestApps.OrchardCore.ContentTransfer.Models;
using CrestApps.OrchardCore.Learning.Assessments;
using CrestApps.OrchardCore.Learning.Coursework;
using CrestApps.OrchardCore.Learning.Packages;
using CrestApps.OrchardCore.Learning.Surveys;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Entities;
using OrchardCore.Users;
using YesSql;

namespace CrestApps.OrchardCore.Learning.IntegrationTests;

/// <summary>
/// Imports a Moodle course backup on the test site, as Bulk Import does in the background.
/// </summary>
internal static class MoodleImports
{
    /// <summary>
    /// Imports a backup and gives the finished entry.
    /// </summary>
    public static async Task<ContentTransferEntry> ImportAsync(LearningSiteFixture fixture, byte[] backup, string ownerName = "admin", bool publish = true)
    {
        var entryId = await fixture.InTenantAsync(async services =>
        {
            var users = services.GetRequiredService<UserManager<IUser>>();
            var admin = await users.FindByNameAsync(ownerName);
            var store = services.GetRequiredService<IContentTransferFileStore>();
            var session = services.GetRequiredService<ISession>();
            var storedName = await store.CreateFileFromStreamAsync(Guid.NewGuid().ToString("n") + ".mbz", new MemoryStream(backup), false);
            var entry = new ContentTransferEntry
            {
                EntryId = Guid.NewGuid().ToString("n")[..26],
                ContentType = LearningConstants.ContentTypes.Course,
                UploadedFileName = "backup-moodle2-course.mbz",
                Owner = await users.GetUserIdAsync(admin),
                StoredFileName = storedName,
                Status = ContentTransferEntryStatus.Pending,
                Direction = ContentTransferDirection.Import,
                CreatedUtc = DateTime.UtcNow,
            };

            entry.Put(new ImportContentOptionsPart
            {
                PublishImportedContent = publish,
                RowContentTypes =
                [
                    LearningConstants.ContentTypes.Course,
                    LearningConstants.ContentTypes.PageLesson,
                    LearningConstants.ContentTypes.FileLesson,
                    LearningConstants.ContentTypes.LinkLesson,
                    PackagesConstants.ContentTypes.Package,
                    AssessmentsConstants.ContentTypes.Quiz,
                    LearningConstants.ContentTypes.TextBlock,
                    CourseworkConstants.ContentTypes.Coursework,
                    LearningSurveysConstants.ContentTypes.FeedbackSurvey,
                    LearningSurveysConstants.ContentTypes.Choice,
                ],
            });

            await session.SaveAsync(entry, false, collection: null);
            await session.SaveChangesAsync();

            return entry.EntryId;
        });

        await fixture.InTenantAsync(services =>
        {
            var method = typeof(ImportFilesBackgroundTask).GetMethod("ProcessEntriesAsync", BindingFlags.NonPublic | BindingFlags.Static, [typeof(IServiceProvider), typeof(string), typeof(CancellationToken)]);

            return (Task)method.Invoke(null, [services, entryId, CancellationToken.None]);
        });

        return await fixture.InTenantAsync(services => services.GetRequiredService<ISession>()
            .Query<ContentTransferEntry, ContentTransferEntryIndex>(index => index.EntryId == entryId)
            .FirstOrDefaultAsync());
    }
}
