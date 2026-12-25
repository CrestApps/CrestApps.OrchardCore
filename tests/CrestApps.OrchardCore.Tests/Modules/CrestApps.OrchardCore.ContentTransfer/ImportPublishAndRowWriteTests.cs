using System.Data;
using System.Security.Claims;
using CrestApps.OrchardCore.ContentTransfer;
using CrestApps.OrchardCore.ContentTransfer.BackgroundTasks;
using CrestApps.OrchardCore.ContentTransfer.Models;
using CrestApps.OrchardCore.Tests.Telephony.Doubles;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Handlers;
using OrchardCore.ContentManagement.Metadata.Models;
using OrchardCore.Contents;
using OrchardCore.Entities;
using OrchardCore.Security;
using OrchardCore.Users;
using YesSql;

namespace CrestApps.OrchardCore.Tests.Modules.ContentTransfer;

/// <summary>
/// Review 4 of the content import: publishing needs the uploader's <c>PublishContent</c>, items are checked one by one
/// by default, and a row whose save fails part way is not committed with its batch.
/// </summary>
public sealed class ImportPublishAndRowWriteTests
{
    [Fact]
    public async Task ANewRowTheUploaderMayNotPublish_IsRefused_AndNothingIsSaved()
    {
        // Arrange
        // New rows were created and published with no PublishContent check, and "publish" comes from the upload form.
        var contentManager = CreateContentManager();
        var progress = new ImportFileProcessStatsPart();

        // Act
        await ProcessNewRowAsync(contentManager.Object, progress, publishes: true, mayPublishAsync: _ => Task.FromResult(false));

        // Assert
        contentManager.Verify(manager => manager.CreateAsync(It.IsAny<ContentItem>(), It.IsAny<VersionOptions>()), Times.Never);
        contentManager.Verify(manager => manager.PublishAsync(It.IsAny<ContentItem>()), Times.Never);
        Assert.Contains(3, progress.Errors);
        Assert.Equal(0, progress.ImportedCount);
    }

    [Fact]
    public async Task ANewRowTheUploaderMayPublish_IsCreatedAndPublished()
    {
        // Arrange
        var contentManager = CreateContentManager();
        var progress = new ImportFileProcessStatsPart();
        ContentItem checkedItem = null;

        // Act
        await ProcessNewRowAsync(contentManager.Object, progress, publishes: true, mayPublishAsync: item =>
        {
            checkedItem = item;

            return Task.FromResult(true);
        });

        // Assert
        Assert.Equal("uploader", checkedItem?.Owner);
        contentManager.Verify(manager => manager.PublishAsync(It.IsAny<ContentItem>()), Times.Once);
        Assert.Equal(1, progress.ImportedCount);
    }

    [Fact]
    public async Task ADraftImport_DoesNotAskWhetherTheUploaderMayPublish()
    {
        // Arrange
        var contentManager = CreateContentManager();
        var progress = new ImportFileProcessStatsPart();

        // Act
        await ProcessNewRowAsync(contentManager.Object, progress, publishes: false, mayPublishAsync: _ => Task.FromResult(false));

        // Assert
        contentManager.Verify(manager => manager.CreateAsync(It.IsAny<ContentItem>(), It.IsAny<VersionOptions>()), Times.Once);
        contentManager.Verify(manager => manager.PublishAsync(It.IsAny<ContentItem>()), Times.Never);
        Assert.Equal(1, progress.ImportedCount);
    }

    [Fact]
    public async Task MayPublishTypeAsync_ChecksPublishContent_OnANewItemOfTheTypeTheUserOwns()
    {
        // Arrange
        object checkedResource = null;
        IEnumerable<IAuthorizationRequirement> checkedRequirements = null;
        var authorizationService = new Mock<IAuthorizationService>();
        authorizationService
            .Setup(service => service.AuthorizeAsync(It.IsAny<ClaimsPrincipal>(), It.IsAny<object>(), It.IsAny<IEnumerable<IAuthorizationRequirement>>()))
            .Callback((ClaimsPrincipal _, object resource, IEnumerable<IAuthorizationRequirement> requirements) =>
            {
                checkedResource = resource;
                checkedRequirements = requirements;
            })
            .ReturnsAsync(AuthorizationResult.Failed());

        // Act
        var allowed = await ImportItemAuthorization.MayPublishTypeAsync(authorizationService.Object, new ClaimsPrincipal(), "Article", "uploader");

        // Assert
        Assert.False(allowed);
        var item = Assert.IsType<ContentItem>(checkedResource);
        Assert.Equal(("Article", "uploader"), (item.ContentType, item.Owner));
        Assert.Equal(CommonPermissions.PublishContent.Name, Assert.Single(checkedRequirements.OfType<PermissionRequirement>()).Permission.Name);
    }

    [Fact]
    public async Task CreatePublishCheckAsync_WhenTheUploaderNoLongerExists_RefusesEveryItem()
    {
        // Arrange
        var entry = CreateEntry(publishes: true);
        entry.Owner = "removed-user";

        // Act
        var mayPublishAsync = await ImportItemAuthorization.CreatePublishCheckAsync(new ServiceCollection().BuildServiceProvider(), entry, new ContentImportOptions());

        // Assert
        Assert.NotNull(mayPublishAsync);
        Assert.False(await mayPublishAsync(new ContentItem { ContentType = "Article" }));
    }

    /// <summary>
    /// Review of round 4: with the per-item check turned off, the publish check asked about a new item of the uploader's
    /// own, so an uploader who may publish only their own content published other people's items. Someone else's item is
    /// now checked as it is.
    /// </summary>
    [Fact]
    public async Task CreatePublishCheckAsync_WhenTheSiteOptsOut_StillChecksSomeoneElsesItemAsItIs()
    {
        // Arrange: the uploader may publish only their own content.
        var user = Mock.Of<IUser>();
        var users = new Mock<UserManager<IUser>>(Mock.Of<IUserStore<IUser>>(), null, null, null, null, null, null, null, null);
        users.Setup(manager => manager.FindByIdAsync("uploader")).ReturnsAsync(user);
        var principals = new Mock<IUserClaimsPrincipalFactory<IUser>>();
        principals.Setup(factory => factory.CreateAsync(user)).ReturnsAsync(new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, "uploader")], "test")));
        var authorizationService = new Mock<IAuthorizationService>();
        authorizationService
            .Setup(service => service.AuthorizeAsync(It.IsAny<ClaimsPrincipal>(), It.IsAny<object>(), It.IsAny<IEnumerable<IAuthorizationRequirement>>()))
            .ReturnsAsync((ClaimsPrincipal _, object resource, IEnumerable<IAuthorizationRequirement> _) =>
                resource is ContentItem { Owner: "uploader" } ? AuthorizationResult.Success() : AuthorizationResult.Failed());

        var services = new ServiceCollection()
            .AddSingleton(users.Object)
            .AddSingleton(principals.Object)
            .AddSingleton(authorizationService.Object)
            .BuildServiceProvider();

        // Act
        var mayPublishAsync = await ImportItemAuthorization.CreatePublishCheckAsync(services, CreateEntry(publishes: true), new ContentImportOptions { RequireEditPermissionPerItem = false });

        // Assert
        Assert.True(await mayPublishAsync(new ContentItem { ContentType = "Article", Owner = "uploader" }));
        Assert.False(await mayPublishAsync(new ContentItem { ContentType = "Article", Owner = "someone-else" }));

        // An item with no owner, such as one a recipe made, isn't the uploader's either.
        Assert.False(await mayPublishAsync(new ContentItem { ContentType = "Article" }));
        Assert.False(await mayPublishAsync(new ContentItem { ContentType = "Article", Owner = string.Empty }));
    }

    [Fact]
    public async Task CreatePublishCheckAsync_ForADraftImport_ChecksNothing()
    {
        var mayPublishAsync = await ImportItemAuthorization.CreatePublishCheckAsync(new ServiceCollection().BuildServiceProvider(), CreateEntry(publishes: false), new ContentImportOptions());

        Assert.Null(mayPublishAsync);
    }

    [Fact]
    public async Task ItemsAreCheckedOneByOne_ByDefault()
    {
        // Arrange
        // RequireEditPermissionPerItem defaulted to false, so an importer could overwrite an item Content Access Control
        // restricts. With the default options, an import whose uploader is gone now changes no existing item.
        var options = new ContentImportOptions();

        // Act
        var mayChangeAsync = await ImportItemAuthorization.CreateAsync(new ServiceCollection().BuildServiceProvider(), CreateEntry(publishes: false), options);

        // Assert
        Assert.True(options.RequireEditPermissionPerItem);
        Assert.NotNull(mayChangeAsync);
        Assert.False(await mayChangeAsync(new ContentItem { ContentType = "Article", Owner = "someone-else" }));
    }

    [Fact]
    public async Task ItemsAreNotCheckedOneByOne_WhenTheSiteOptsOut()
    {
        var mayChangeAsync = await ImportItemAuthorization.CreateAsync(
            new ServiceCollection().BuildServiceProvider(),
            CreateEntry(publishes: false),
            new ContentImportOptions { RequireEditPermissionPerItem = false });

        Assert.Null(mayChangeAsync);
    }

    [Fact]
    public async Task ARowWhoseUpdateFailsAfterItsDraftWasAskedFor_IsNotRecordedAsARowError_ButStopsTheBatch()
    {
        // Arrange
        // The draft (or the unpublish of a type that isn't versionable) was committed with the batch while the error
        // file said the row was not imported. The row now fails its batch, which is rolled back and runs again without it.
        var contentManager = CreateContentManager();
        contentManager.Setup(manager => manager.UpdateAsync(It.IsAny<ContentItem>())).ThrowsAsync(new InvalidOperationException("A handler failed."));
        var progress = new ImportFileProcessStatsPart();
        var draftAskedFor = false;

        // Act
        var exception = await Assert.ThrowsAsync<ImportRowWriteException>(() => ImportFilesBackgroundTask.ProcessRowAsync(
            CreateEntry(publishes: false),
            new ContentItem { ContentItemId = "4xarticle00000000000000000", ContentType = "Article", Owner = "owner" },
            3,
            CreateRow(out var columns),
            columns,
            new ContentTypeDefinition("Article", "Article"),
            contentManager.Object,
            CreateImportManager(),
            progress,
            new PassThroughStringLocalizer<ImportPublishAndRowWriteTests>(),
            new ImportRunTelemetry(NullLogger.Instance, "entry", 0),
            isNew: false,
            versionToSaveAsync: item =>
            {
                draftAskedFor = true;

                return Task.FromResult(item);
            }));

        // Assert
        Assert.True(draftAskedFor);
        Assert.Equal(3, exception.RowIndex);
        Assert.Equal("A handler failed.", exception.Message);
        Assert.Equal(0, progress.ImportedCount);
    }

    [Fact]
    public async Task ARowThatFailsBeforeItChangesItsItem_IsStillRecordedAsARowError()
    {
        // Arrange
        var contentManager = CreateContentManager();
        contentManager.Setup(manager => manager.ValidateAsync(It.IsAny<ContentItem>())).ThrowsAsync(new InvalidOperationException("A validator failed."));
        var progress = new ImportFileProcessStatsPart();

        // Act
        await ProcessNewRowAsync(contentManager.Object, progress, publishes: false, mayPublishAsync: null);

        // Assert
        Assert.Contains(3, progress.Errors);
        contentManager.Verify(manager => manager.CreateAsync(It.IsAny<ContentItem>(), It.IsAny<VersionOptions>()), Times.Never);
    }

    [Fact]
    public void AFailedWriteRow_IsSkippedOnce_WithItsError()
    {
        // Arrange
        var progress = new ImportFileProcessStatsPart();

        // Act
        ImportFilesBackgroundTask.RecordFailedWriteRow(progress, 7, "A handler failed.");
        var skipped = ImportFilesBackgroundTask.TakeFailedWriteRow(progress, 7, out var error);
        var skippedAgain = ImportFilesBackgroundTask.TakeFailedWriteRow(progress, 7, out _);

        // Assert
        Assert.True(skipped);
        Assert.Equal("A handler failed.", error);
        Assert.False(skippedAgain);
        Assert.False(ImportFilesBackgroundTask.TakeFailedWriteRow(progress, 8, out _));
    }

    [Fact]
    public async Task CancelSessionAsync_RollsTheSessionBack_AndSwallowsAFailure()
    {
        // Arrange
        // A YesSql session that saved once commits its open transaction when it is disposed, so a failed batch must be
        // cancelled or it is committed without its progress.
        var session = new Mock<ISession>();
        session.Setup(s => s.CancelAsync()).ThrowsAsync(new InvalidOperationException("The connection is closed."));

        // Act
        await ImportFilesBackgroundTask.CancelSessionAsync(session.Object, NullLogger.Instance);

        // Assert
        session.Verify(s => s.CancelAsync(), Times.Once);
    }

    private static Task ProcessNewRowAsync(IContentManager contentManager, ImportFileProcessStatsPart progress, bool publishes, Func<ContentItem, Task<bool>> mayPublishAsync)
        => ImportFilesBackgroundTask.ProcessRowAsync(
            CreateEntry(publishes),
            new ContentItem { ContentItemId = "4xnew0000000000000000000000", ContentType = "Article" },
            3,
            CreateRow(out var columns),
            columns,
            new ContentTypeDefinition("Article", "Article"),
            contentManager,
            CreateImportManager(),
            progress,
            new PassThroughStringLocalizer<ImportPublishAndRowWriteTests>(),
            new ImportRunTelemetry(NullLogger.Instance, "entry", 0),
            isNew: true,
            mayPublishAsync: mayPublishAsync);

    private static ContentTransferEntry CreateEntry(bool publishes)
    {
        var entry = new ContentTransferEntry { EntryId = "entry", ContentType = "Article", Owner = "uploader", Author = "uploader" };
        entry.Alter<ImportContentOptionsPart>(options => options.PublishImportedContent = publishes);

        return entry;
    }

    private static DataRow CreateRow(out DataColumnCollection columns)
    {
        var table = new DataTable();
        table.Columns.Add("Title");
        columns = table.Columns;

        return table.NewRow();
    }

    private static IContentImportManager CreateImportManager()
    {
        var importManager = new Mock<IContentImportManager>();
        importManager.Setup(manager => manager.ImportAsync(It.IsAny<ContentImportContext>())).Returns(Task.CompletedTask);

        return importManager.Object;
    }

    private static Mock<IContentManager> CreateContentManager()
    {
        var contentManager = new Mock<IContentManager>();
        contentManager.Setup(manager => manager.ValidateAsync(It.IsAny<ContentItem>())).ReturnsAsync(new ContentValidateResult());
        contentManager.Setup(manager => manager.CreateAsync(It.IsAny<ContentItem>(), It.IsAny<VersionOptions>())).ReturnsAsync(true);
        contentManager.Setup(manager => manager.UpdateAsync(It.IsAny<ContentItem>())).Returns(Task.CompletedTask);
        contentManager.Setup(manager => manager.PublishAsync(It.IsAny<ContentItem>())).ReturnsAsync(true);
        contentManager.Setup(manager => manager.SaveDraftAsync(It.IsAny<ContentItem>())).Returns(Task.CompletedTask);

        return contentManager;
    }
}
