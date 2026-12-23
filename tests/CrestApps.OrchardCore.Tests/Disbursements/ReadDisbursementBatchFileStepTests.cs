using System.Text.Json.Nodes;
using CrestApps.OrchardCore.Banking.AchOrigination;
using CrestApps.OrchardCore.Banking.AchOrigination.Models;
using CrestApps.OrchardCore.Banking.AchOrigination.Services;
using CrestApps.OrchardCore.Banking.Disbursements;
using CrestApps.OrchardCore.Banking.Disbursements.DataPipelines;
using CrestApps.OrchardCore.Banking.Disbursements.Models;
using CrestApps.OrchardCore.Banking.Disbursements.Services;
using CrestApps.OrchardCore.Core.SourceAccess;
using CrestApps.OrchardCore.SourceAccess;
using CrestApps.OrchardCore.Tests.AchOrigination;
using CrestApps.OrchardCore.Tests.Doubles;
using CrestApps.OrchardCore.Tests.Telephony.Doubles;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using OrchardCore.DataPipelines.Models;
using OrchardCore.DataPipelines.Steps;
using OrchardCore.DataSources;
using OrchardCore.Modules;
using OrchardCore.Notifications;
using OrchardCore.Notifications.Models;
using OrchardCore.Security.Permissions;
using OrchardCore.Users;
using OrchardCore.Users.Models;

namespace CrestApps.OrchardCore.Tests.Disbursements;

/// <summary>
/// The Read a disbursement batch file step hands the bank files of released batches to the pipeline, once each, and
/// only to a publisher who may manage disbursements and download and send bank files.
/// </summary>
public sealed class ReadDisbursementBatchFileStepTests
{
    private static readonly Permission[] _permissions =
    [
        DisbursementsPermissions.ManageDisbursements,
        AchOriginationPermissions.TransmitAchFiles,
        AchOriginationPermissions.DownloadAchFiles,
    ];

    [Fact]
    public async Task ExecuteAsync_WritesTheFilesOfReleasedBatches_AndNextTimeOnlyNewOnes()
    {
        // Arrange
        var context = new DisbursementsTestContext();
        var origin = await context.OriginAsync();
        var ach = await context.AchAsync(origin, await context.PayeeAsync());
        var (batch, _) = await context.Service.CreateBatchAsync("Nacha", [ach.ItemId], new DateOnly(2026, 11, 16), TestContext.Current.CancellationToken);
        await context.Service.ReleaseBatchAsync(batch, TestContext.Current.CancellationToken);
        var state = new DataPipelineState();
        var temporary = Directory.CreateTempSubdirectory("disbursement-step").FullName;

        try
        {
            // Act
            var first = (await RunAsync(context, state, temporary)).Files;
            var second = (await RunAsync(context, state, temporary)).Files;

            // Assert
            var file = Assert.Single(first);
            Assert.Equal((AchFileStatus.Transmitted, "Nightly"), (context.Ach.Files.Entries[0].Status, context.Ach.Files.Entries[0].TransmittedBy));
            Assert.Equal(("Nightly", context.Banking.Now), (batch.DeliveredBy, batch.DeliveredUtc));
            Assert.Equal(batch.FileName, file.FileName);
            Assert.Equal(context.Files.Files[batch.ItemId], await File.ReadAllBytesAsync(file.Path, TestContext.Current.CancellationToken));
            Assert.Empty(second);
        }
        finally
        {
            Directory.Delete(temporary, recursive: true);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ExecuteAsync_LeavesAFileAPersonSentOrTheBankRefused_AndDoesNotOfferItAgain(bool rejected)
    {
        // Arrange
        var context = new DisbursementsTestContext();
        var origin = await context.OriginAsync();
        var ach = await context.AchAsync(origin, await context.PayeeAsync());
        var (batch, _) = await context.Service.CreateBatchAsync("Nacha", [ach.ItemId], new DateOnly(2026, 11, 16), TestContext.Current.CancellationToken);
        await context.Service.ReleaseBatchAsync(batch, TestContext.Current.CancellationToken);
        var file = Assert.Single(context.Ach.Files.Entries);
        var changed = rejected
            ? await context.Ach.FileService.RejectAsync(file.ItemId, "The bank refused it", cancellationToken: TestContext.Current.CancellationToken)
            : await context.Ach.FileService.MarkTransmittedAsync(file.ItemId, "pat", TestContext.Current.CancellationToken);

        // Act
        var files = (await RunAsync(context, new DataPipelineState(), Path.GetTempPath())).Files;

        // Assert
        Assert.True(changed.Succeeded, changed.Message);
        Assert.Empty(files);
    }

    [Theory]
    [InlineData(nameof(DisbursementsPermissions.ManageDisbursements))]
    [InlineData(nameof(AchOriginationPermissions.TransmitAchFiles))]
    [InlineData(nameof(AchOriginationPermissions.DownloadAchFiles))]
    public async Task ExecuteAsync_ForAPublisherWithoutOneOfThePermissions_ReadsNoFile(string missing)
    {
        // Arrange
        using var folder = new TemporaryFolder();
        var context = new DisbursementsTestContext();
        await ReleaseAsync(context, "statement-1");

        // Act
        var exception = await Assert.ThrowsAsync<InvalidOperationException>(() => RunAsync(context, new DataPipelineState(), folder.Path, grants: _permissions.Where(permission => permission.Name != missing).ToArray()));

        // Assert
        Assert.Contains(missing, exception.Message, StringComparison.Ordinal);
        Assert.Empty(Directory.GetFiles(folder.Path));
        Assert.Equal(AchFileStatus.Created, context.Ach.Files.Entries[0].Status);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ARunThatFailsAfterItHandedTheFileOver_NeverDeliversItAgain(bool beforeFilesWereRecorded)
    {
        // Arrange
        using var folder = new TemporaryFolder();
        var context = new DisbursementsTestContext();
        var batch = await ReleaseAsync(context, "statement-1");
        var state = new DataPipelineState();

        if (beforeFilesWereRecorded)
        {
            context.ForgetFiles();
        }

        // Act: the upload worked, then another step failed. The next runs find it taken, and time does not pay it.
        var failed = await RunAsync(context, state, folder.Path, succeeds: false);
        var next = await RunAsync(context, state, folder.Path);
        var file = Assert.Single(context.Ach.Files.Entries);
        var sentByAPerson = await context.Ach.FileService.TransmitAsync(file.ItemId, TestContext.Current.CancellationToken);
        context.Banking.Now = context.Banking.Now.AddDays(30);
        var settled = await context.Service.SettleReleasedBatchesAsync(3, TestContext.Current.CancellationToken);

        // Assert
        Assert.Single(failed.Files);
        Assert.Empty(next.Files);
        Assert.Null(batch.DeliveredUtc);
        Assert.Equal((AchFileStatus.Transmitting, "Nightly", batch.ItemId), (file.Status, file.TransmittedBy, file.GroupId));
        Assert.False(sentByAPerson.Succeeded);
        Assert.Equal((0, DisbursementBatchStatus.Released), (settled, batch.Status));
    }

    [Fact]
    public async Task ADownloadedFile_IsHeld_AndDeliveredOnceAPersonSaysItWasNotUploaded_ThoughLaterOnesWereDelivered()
    {
        // Arrange
        using var folder = new TemporaryFolder();
        var context = new DisbursementsTestContext();
        var state = new DataPipelineState();
        var first = await ReleaseAsync(context, "statement-1");
        var file = context.Ach.Files.Entries[0];
        await context.Ach.FileService.DownloadAsync(file.ItemId, TestContext.Current.CancellationToken);
        context.Banking.Now = context.Banking.Now.AddMinutes(5);
        var second = await ReleaseAsync(context, "statement-2", isAnother: true);

        // Act
        var held = await RunAsync(context, state, folder.Path);
        var stillHeld = await RunAsync(context, state, folder.Path);
        await context.Ach.FileService.ConfirmNotUploadedAsync(file.ItemId, TestContext.Current.CancellationToken);
        var delivered = await RunAsync(context, state, folder.Path);

        // Assert
        Assert.Equal(second.FileName, Assert.Single(held.Files).FileName);
        Assert.Empty(stillHeld.Files);
        Assert.Equal(first.FileName, Assert.Single(delivered.Files).FileName);
        Assert.Equal(AchFileStatus.Transmitted, file.Status);
    }

    [Fact]
    public async Task AFileTheBankAnswered_IsNotDelivered_ThoughNobodyMarkedItSent()
    {
        // Arrange
        using var folder = new TemporaryFolder();
        var context = new DisbursementsTestContext();
        await ReleaseAsync(context, "statement-1");
        await context.Ach.FileService.DownloadAsync(context.Ach.Files.Entries[0].ItemId, TestContext.Current.CancellationToken);
        await context.ReturnAsync(context.Store.Entries[0], "R01", markSent: false);

        // Act
        var run = await RunAsync(context, new DataPipelineState(), folder.Path);

        // Assert
        Assert.Empty(run.Files);
        Assert.Equal(AchFileStatus.Transmitted, context.Ach.Files.Entries[0].Status);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AFileFromBeforeFilesWereRecorded_ThatTheBankSentANoticeAbout_IsNotDelivered(bool applied)
    {
        // Arrange: a person uploaded the file by hand, and the bank asks for a correction of one of its payments.
        using var folder = new TemporaryFolder();
        var context = new DisbursementsTestContext();
        await ReleaseAsync(context, "statement-1");
        context.ForgetFiles();
        await context.ReturnAsync(context.Store.Entries[0], "C01", "987654321", applyNotices: applied);

        // Act
        var run = await RunAsync(context, new DataPipelineState(), folder.Path);

        // Assert
        var file = Assert.Single(context.Ach.Files.Entries);
        Assert.Empty(run.Files);
        Assert.Equal((AchFileStatus.Transmitted, context.Banking.Now), (file.Status, file.ProcessedUtc));
        Assert.Equal(file.ItemId, Assert.Single(context.Ach.Items.Entries).FileId);
    }

    [Fact]
    public async Task AFileFromBeforeFilesWereRecorded_IsDelivered_WhenANoticeWithItsTraceNumberNamesAnotherBank()
    {
        // Arrange
        using var folder = new TemporaryFolder();
        var context = new DisbursementsTestContext();
        await ReleaseAsync(context, "statement-1");
        context.ForgetFiles();
        await context.Ach.ReturnService.ImportAsync(new AchReturnImportRequest
        {
            Content = AchReturnFiles.Build(new AchReturnFiles.Line(context.Store.Entries[0].TraceNumber, "C01", 0, "01100001", "987654321")),
        }, TestContext.Current.CancellationToken);

        // Act
        var run = await RunAsync(context, new DataPipelineState(), folder.Path);

        // Assert
        Assert.Single(run.Files);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("Uploaded 'files.zip' to sftp://bank/files.zip")]
    [InlineData("Saved '{0}' to the media library.")]
    [InlineData("Sent '{0}' by email to bank@example.com")]
    [InlineData("Shared '{0}' with bank@example.com until 2026-11-30 00:00:00Z.")]
    public async Task ARunThatDoesNotSayItDeliveredTheFile_LeavesItBeingSent_AndIsReported(string delivery)
    {
        // Arrange
        using var folder = new TemporaryFolder();
        var context = new DisbursementsTestContext();
        var state = new DataPipelineState();
        var batch = await ReleaseAsync(context, "statement-1");
        var file = context.Ach.Files.Entries[0];

        // Act
        var run = await RunAsync(context, state, folder.Path, deliver: file => delivery?.Replace("{0}", file.FileName, StringComparison.Ordinal));
        var next = await RunAsync(context, state, folder.Path);

        // Assert
        Assert.Single(run.Files);
        Assert.Empty(next.Files);
        Assert.Equal((AchFileStatus.Transmitting, null), (file.Status, batch.DeliveredUtc));
        Assert.Contains(file.ItemId, Assert.Single(run.Log.At(LogLevel.Error)), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("Uploaded '{0}' to sftp://bank.example:22/in/{0}")]
    [InlineData("Uploaded '{0}' to ftp://bank.example:21/in/{0}")]
    [InlineData("Uploaded '{0}' to ftps://bank.example:21/in/{0}")]
    [InlineData("Sent '{0}' to https://bank.example/files (200)")]
    public async Task AFileAStepSentToAServerOrAWebApi_IsRecordedAsSent(string delivery)
    {
        // Arrange
        using var folder = new TemporaryFolder();
        var context = new DisbursementsTestContext();
        await ReleaseAsync(context, "statement-1");

        // Act
        var run = await RunAsync(context, new DataPipelineState(), folder.Path, deliver: file => delivery.Replace("{0}", file.FileName, StringComparison.Ordinal));

        // Assert
        Assert.Equal(AchFileStatus.Transmitted, context.Ach.Files.Entries[0].Status);
        Assert.Empty(run.Log.Entries);
    }

    [Fact]
    public async Task AFileALineOfTheBankWaitsFor_IsNotDelivered_UntilAPersonAnswersTheLine()
    {
        // Arrange: the bank answers about a file that is not recorded as sent.
        using var folder = new TemporaryFolder();
        var context = new DisbursementsTestContext();
        var state = new DataPipelineState();
        await ReleaseAsync(context, "statement-1");
        await context.ReturnAsync(context.Store.Entries[0], "R01", markSent: false);

        // Act
        var waiting = await RunAsync(context, state, folder.Path);
        await context.Ach.ReturnService.ReviewAsync(context.Ach.Items.Entries[0].ItemId, "Another business", SourceAccessFilter.Unrestricted, TestContext.Current.CancellationToken);
        var after = await RunAsync(context, state, folder.Path);

        // Assert
        Assert.Empty(waiting.Files);
        Assert.Single(after.Files);
    }

    [Fact]
    public async Task AFileThatCannotBeRecorded_IsLoggedByItsBatch_WithoutThePayeeOrTheAmount()
    {
        // Arrange: a payment of a batch from before files were recorded is in another file already.
        using var folder = new TemporaryFolder();
        var context = new DisbursementsTestContext();
        var batch = await ReleaseAsync(context, "statement-1");
        var payment = context.Store.Entries[0];
        var messages = new List<string>();
        context.ForgetFiles();
        context.Ach.Entries.Entries.Add(new AchOriginatedEntry { ItemId = "other", FileId = "other", OwnerKind = DisbursementsConstants.AchOwnerKind, OwnerId = payment.ItemId, TraceNumber = payment.TraceNumber, Name = payment.PayeeName, Amount = payment.Amount });

        // Act
        var run = await RunAsync(context, new DataPipelineState(), folder.Path, messages: messages);

        // Assert
        Assert.Empty(run.Files);
        var message = Assert.Single(messages);
        Assert.Contains(batch.ItemId, message, StringComparison.Ordinal);
        Assert.Contains("recorded", message, StringComparison.Ordinal);
        Assert.DoesNotContain("Doe", message, StringComparison.Ordinal);
        Assert.DoesNotContain("250.50", message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AFileFromBeforeFilesWereRecorded_IsNotDelivered_WhileALineSomeoneWithoutAccessImportedCanBeAboutIt()
    {
        // Arrange: a person uploaded the file by hand. The batch gets its record long after the bank's answer.
        using var folder = new TemporaryFolder();
        var context = new DisbursementsTestContext();
        var state = new DataPipelineState();
        await ReleaseAsync(context, "statement-1");
        context.ForgetFiles();
        context.Banking.Now = context.Banking.Now.AddMinutes(5);
        await context.ReturnAsync(context.Store.Entries[0], "R01", access: new SourceAccessFilter(["PayStatement"], []));
        context.Banking.Now = context.Banking.Now.AddMinutes(5);

        // Act
        var waiting = await RunAsync(context, state, folder.Path);
        var answer = await context.Ach.ReturnService.ConfirmNotReturnedAsync(context.Ach.Items.Entries[0].ItemId, [context.Store.Entries[0].ItemId], "Another business", null, TestContext.Current.CancellationToken);
        var after = await RunAsync(context, state, folder.Path);

        // Assert
        Assert.Empty(waiting.Files);
        Assert.True(answer.Succeeded, answer.Message);
        Assert.Single(after.Files);
    }

    [Fact]
    public async Task AStepThatNothingReads_TakesNoFile()
    {
        // Arrange
        using var folder = new TemporaryFolder();
        var context = new DisbursementsTestContext();
        var state = new DataPipelineState();
        await ReleaseAsync(context, "statement-1");

        // Act
        await RunAsync(context, state, folder.Path, isConnected: false);
        var status = context.Ach.Files.Entries[0].Status;
        var next = await RunAsync(context, state, folder.Path);

        // Assert
        Assert.Equal(AchFileStatus.Created, status);
        Assert.Single(next.Files);
    }

    [Fact]
    public async Task AFileWhoseArrivalDayHasPassed_IsNotDelivered()
    {
        // Arrange
        using var folder = new TemporaryFolder();
        var context = new DisbursementsTestContext();
        await ReleaseAsync(context, "statement-1");
        context.Banking.Now = context.Banking.Now.AddDays(10);

        // Act
        var run = await RunAsync(context, new DataPipelineState(), folder.Path);

        // Assert
        Assert.Empty(run.Files);
        Assert.Equal(AchFileStatus.Created, context.Ach.Files.Entries[0].Status);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AFileThatCouldNotBeRead_IsDeliveredByALaterRun_ThoughLaterOnesWereDelivered(bool beforeFilesWereRecorded)
    {
        // Arrange
        using var folder = new TemporaryFolder();
        var context = new DisbursementsTestContext();
        var state = new DataPipelineState();
        var first = await ReleaseAsync(context, "statement-1");
        var content = context.Files.Files[first.ItemId];

        if (beforeFilesWereRecorded)
        {
            context.ForgetFiles();
        }

        context.Files.Files.Remove(first.ItemId);
        context.Banking.Now = context.Banking.Now.AddMinutes(5);
        var second = await ReleaseAsync(context, "statement-2", isAnother: true);

        // Act
        var without = await RunAsync(context, state, folder.Path);
        context.Files.Files[first.ItemId] = content;
        var with = await RunAsync(context, state, folder.Path);
        var last = await RunAsync(context, state, folder.Path);

        // Assert
        Assert.Equal(second.FileName, Assert.Single(without.Files).FileName);
        Assert.Equal(first.FileName, Assert.Single(with.Files).FileName);
        Assert.Empty(last.Files);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ARunThatLostTheFileBeforeItEnded_IsReported(bool markedSent)
    {
        // Arrange
        using var folder = new TemporaryFolder();
        var context = new DisbursementsTestContext();
        await ReleaseAsync(context, "statement-1");
        var file = context.Ach.Files.Entries[0];

        // Act: the upload takes long, and a person settles the file meanwhile.
        var run = await RunAsync(context, new DataPipelineState(), folder.Path, beforeItSucceeds: async () =>
        {
            context.Banking.Now = context.Banking.Now.AddMinutes(31);
            var changed = markedSent
                ? await context.Ach.FileService.MarkTransmittedAsync(file.ItemId, "pat", TestContext.Current.CancellationToken)
                : await context.Ach.FileService.ReopenAsync(file.ItemId, TestContext.Current.CancellationToken);

            Assert.True(changed.Succeeded, changed.Message);
        });

        // Assert
        Assert.Single(run.Files);
        Assert.Equal(markedSent ? AchFileStatus.Transmitted : AchFileStatus.Created, file.Status);
        Assert.Contains(file.ItemId, Assert.Single(run.Log.At(LogLevel.Error)), StringComparison.Ordinal);
    }

    [Fact]
    public async Task AFileLetGoOutAgain_IsDeliveredByTheNextRun_ThoughLaterOnesWereDelivered()
    {
        // Arrange: the first file's run failed, and a later batch was delivered since.
        using var folder = new TemporaryFolder();
        var context = new DisbursementsTestContext();
        var first = await ReleaseAsync(context, "statement-1");
        var state = new DataPipelineState();
        await RunAsync(context, state, folder.Path, succeeds: false);
        context.Banking.Now = context.Banking.Now.AddMinutes(5);
        var second = await ReleaseAsync(context, "statement-2", isAnother: true);
        var between = await RunAsync(context, state, folder.Path);

        // Act
        context.Banking.Now = context.Banking.Now.AddMinutes(30);
        var reopened = await context.Ach.FileService.ReopenAsync(context.Ach.Files.Entries.Single(file => file.GroupId == first.ItemId).ItemId, TestContext.Current.CancellationToken);
        var after = await RunAsync(context, state, folder.Path);
        var last = await RunAsync(context, state, folder.Path);

        // Assert
        Assert.True(reopened.Succeeded, reopened.Message);
        Assert.Equal(second.FileName, Assert.Single(between.Files).FileName);
        Assert.Equal(first.FileName, Assert.Single(after.Files).FileName);
        Assert.Empty(last.Files);
        Assert.All(context.Ach.Files.Entries, file => Assert.Equal(AchFileStatus.Transmitted, file.Status));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task WhileARunHasTheFile_NobodyElseSendsIt_AndARejectionNeedsTheBanksWord(bool rejected)
    {
        // Arrange
        using var folder = new TemporaryFolder();
        var context = new DisbursementsTestContext();
        await ReleaseAsync(context, "statement-1");
        var file = context.Ach.Files.Entries[0];
        AchFileActionResult sent = null;
        AchFileActionResult unconfirmed = null;

        // Act: between the delivery and the end of the run.
        var run = await RunAsync(context, new DataPipelineState(), folder.Path, beforeItSucceeds: async () =>
        {
            sent = await context.Ach.FileService.TransmitAsync(file.ItemId, TestContext.Current.CancellationToken);
            unconfirmed = await context.Ach.FileService.RejectAsync(file.ItemId, "Not sent", cancellationToken: TestContext.Current.CancellationToken);

            if (rejected)
            {
                context.Banking.Now = context.Banking.Now.AddMinutes(31);
                Assert.True((await context.Ach.FileService.RejectAsync(file.ItemId, "Not sent", notProcessed: true, TestContext.Current.CancellationToken)).Succeeded);
            }
        });

        // Assert: a file recorded as rejected though the bank has it is an error someone must hear of.
        Assert.Single(run.Files);
        Assert.False(sent.Succeeded);
        Assert.False(unconfirmed.Succeeded);
        Assert.Equal(rejected ? AchFileStatus.Rejected : AchFileStatus.Transmitted, file.Status);

        if (rejected)
        {
            Assert.Contains(file.ItemId, Assert.Single(run.Log.At(LogLevel.Error)), StringComparison.Ordinal);
        }
        else
        {
            Assert.Empty(run.Log.Entries);
        }
    }

    [Fact]
    public async Task APreview_TakesNoFile()
    {
        // Arrange
        using var folder = new TemporaryFolder();
        var context = new DisbursementsTestContext();
        await ReleaseAsync(context, "statement-1");

        // Act
        var preview = await RunAsync(context, new DataPipelineState(), folder.Path, isPreview: true);

        // Assert
        Assert.Single(preview.Files);
        Assert.Equal(AchFileStatus.Created, context.Ach.Files.Entries[0].Status);
    }

    [Fact]
    public async Task TheNoticeOfAFileThatCouldNotBeRecordedAsSent_GoesToThePublisher_AndLinksToTheFile()
    {
        // Arrange
        var sent = new List<(object User, NotificationMessage Message)>();
        var notifications = new Mock<INotificationService>();
        var publisher = new User { UserId = "publisher", UserName = "pat" };
        var users = new Mock<UserManager<IUser>>(Mock.Of<IUserStore<IUser>>(), null, null, null, null, null, null, null, null);

        notifications.Setup(service => service.SendAsync(It.IsAny<object>(), It.IsAny<INotificationMessage>(), It.IsAny<CancellationToken>()))
            .Callback((object user, INotificationMessage message, CancellationToken _) => sent.Add((user, (NotificationMessage)message)))
            .ReturnsAsync(new NotificationSendResult());
        users.Setup(manager => manager.FindByIdAsync("publisher")).ReturnsAsync(publisher);

        var services = new ServiceCollection().AddSingleton(notifications.Object).AddSingleton(users.Object).BuildServiceProvider();
        var localizer = RecipeRoundTrip.Localizer<UnconfirmedAchFileNotifier>();

        // Act: nobody is told without the Notifications feature or for a user who is gone.
        await UnconfirmedAchFileNotifier.SendAsync(services, localizer, "file-1", "ach.txt", "Nightly", "publisher", "The file was rejected.");
        await UnconfirmedAchFileNotifier.SendAsync(services, localizer, "file-1", "ach.txt", "Nightly", "gone", null);
        await UnconfirmedAchFileNotifier.SendAsync(new ServiceCollection().BuildServiceProvider(), localizer, "file-1", "ach.txt", "Nightly", "publisher", null);

        await UnconfirmedAchFileNotifier.SendAsync(services, localizer, "file-2", "ach.txt", "Nightly", "publisher", null, isDelivered: false);

        // Assert
        Assert.Equal(2, sent.Count);
        Assert.Contains("none of its steps uploaded it to a server or sent it to a web API", sent[1].Message.Summary, StringComparison.Ordinal);
        Assert.Contains("could not be recorded as sent", sent[0].Message.Summary, StringComparison.Ordinal);
        var (user, message) = sent[0];
        Assert.Same(publisher, user);
        Assert.Equal((AchOriginationConstants.UnconfirmedFileNotificationType, "file-1"), (message.Type, message.ReferenceId));
        Assert.EndsWith("/ach-files/details/file-1", message.Url, StringComparison.Ordinal);
        Assert.Contains("Nightly", message.Summary, StringComparison.Ordinal);
    }

    private static async Task<DisbursementBatch> ReleaseAsync(DisbursementsTestContext context, string sourceId, bool isAnother = false)
    {
        var origin = isAnother ? await context.Banking.Manager.FindByIdAsync(context.Ach.Profiles.Entries[0].BankAccountId, TestContext.Current.CancellationToken) : await context.OriginAsync();
        var ach = await context.AchAsync(origin, await context.PayeeAsync(staffId: sourceId), sourceId: sourceId);
        var (batch, problems) = await context.Service.CreateBatchAsync("Nacha", [ach.ItemId], new DateOnly(2026, 11, 16), TestContext.Current.CancellationToken);

        Assert.Empty(problems);
        Assert.Empty(await context.Service.ReleaseBatchAsync(batch, TestContext.Current.CancellationToken));

        return batch;
    }

    private static async Task<(List<DataPipelineFile> Files, RecordingLogger<UnconfirmedAchFileNotifier> Log)> RunAsync(
        DisbursementsTestContext context,
        DataPipelineState state,
        string temporary,
        Permission[] grants = null,
        bool succeeds = true,
        bool isPreview = false,
        Func<Task> beforeItSucceeds = null,
        Func<DataPipelineFile, string> deliver = null,
        bool isConnected = true,
        List<string> messages = null)
    {
        var log = new RecordingLogger<UnconfirmedAchFileNotifier>();
        var clock = new Mock<IClock>();

        clock.SetupGet(entry => entry.UtcNow).Returns(() => context.Banking.Now);

        var services = new ServiceCollection()
            .AddSingleton(TestSecurity.Granting(grants ?? _permissions))
            .AddSingleton<IDisbursementBatchManager>(context.Batches)
            .AddSingleton<IDisbursementFileStore>(context.Files)
            .AddSingleton<IDisbursementService>(context.Service)
            .AddSingleton<IAchFileService>(context.Ach.FileService)
            .AddSingleton(context.Registrar)
            .AddSingleton<ISourceAccessService>(new SourceAccessService([]))
            .AddSingleton(clock.Object)
            .AddSingleton(new UnconfirmedAchFileNotifier(log, RecipeRoundTrip.Localizer<UnconfirmedAchFileNotifier>()))
            .AddSingleton(provider => new DisbursementFileRecorder(provider, NullLogger<DisbursementFileRecorder>.Instance))
            .BuildServiceProvider();
        var output = new RecordingOutput(isConnected);
        var step = new DataPipelineStep { StepId = "read", Type = ReadDisbursementBatchFileStep.StepName };

        var run = new DataPipelineRunContext
        {
            PipelineName = "Nightly",
            User = TestSecurity.User("admin"),
            State = new DataPipelineState(state.ToDictionary()),
            TemporaryDirectory = temporary,
            IsPreview = isPreview,
        };
        var stepContext = new DataPipelineStepContext(
            step,
            run,
            new Dictionary<string, DataPipelineInput>(),
            new Dictionary<string, DataPipelineOutput> { [DataPipelinePort.Output] = output },
            new DataPipelineStepMetrics(),
            entry => messages?.Add(entry.Message),
            TestContext.Current.CancellationToken,
            services);

        await new ReadDisbursementBatchFileStep().ExecuteAsync(stepContext);

        if (!succeeds)
        {
            return (output.Files, log);
        }

        if (beforeItSucceeds is not null)
        {
            await beforeItSucceeds();
        }

        // What a destination says of each file it took.
        foreach (var file in output.Files)
        {
            if ((deliver is null ? $"Uploaded '{file.FileName}' to sftp://bank/{file.FileName}" : deliver(file)) is { } description)
            {
                run.AddDelivery(new DataPipelineDelivery { StepId = "upload", Description = description });
            }
        }

        foreach (var action in run.SucceededActions)
        {
            await action(services, TestContext.Current.CancellationToken);
        }

        // The pipeline keeps its values only when the run succeeds.
        if (!isPreview)
        {
            foreach (var key in run.State.Keys)
            {
                state.Set(key, run.State.Get<JsonNode>(key));
            }
        }

        return (output.Files, log);
    }

    private sealed class TemporaryFolder : IDisposable
    {
        public string Path { get; } = Directory.CreateTempSubdirectory("disbursement-step").FullName;

        public void Dispose()
            => Directory.Delete(Path, recursive: true);
    }

    private sealed class RecordingOutput : DataPipelineOutput
    {
        private readonly bool _isConnected;

        public RecordingOutput(bool isConnected)
        {
            _isConnected = isConnected;
        }

        public List<DataPipelineFile> Files { get; } = [];

        public override DataPipelinePort Port { get; } = new(DataPipelinePort.Output, "Files", DataPipelinePortKind.Files);

        public override bool IsConnected => _isConnected;

        public override bool IsClosed => false;

        public override IReadOnlyList<DataField> Fields => [];

        public override ValueTask WriteAsync(DataBatch batch, CancellationToken cancellationToken)
            => ValueTask.CompletedTask;

        public override ValueTask WriteFileAsync(DataPipelineFile file, CancellationToken cancellationToken)
        {
            Files.Add(file);

            return ValueTask.CompletedTask;
        }
    }
}
