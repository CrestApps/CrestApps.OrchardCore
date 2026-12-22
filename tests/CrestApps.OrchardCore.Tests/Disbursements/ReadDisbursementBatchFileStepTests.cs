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
using OrchardCore.Users;
using OrchardCore.Users.Models;

namespace CrestApps.OrchardCore.Tests.Disbursements;

/// <summary>
/// The Read a disbursement batch file step hands the bank files of released batches to the pipeline, once each, and
/// only to a publisher who may manage disbursements.
/// </summary>
public sealed class ReadDisbursementBatchFileStepTests
{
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

    [Fact]
    public async Task ExecuteAsync_ForAPublisherWhoMayNotManageDisbursements_Fails()
    {
        // Arrange
        var context = new DisbursementsTestContext();

        // Act + Assert
        await Assert.ThrowsAsync<InvalidOperationException>(() => RunAsync(context, new DataPipelineState(), Path.GetTempPath(), grant: DisbursementsPermissions.ViewDisbursements));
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
            context.Ach.Files.Entries.Clear();
        }

        // Act: the upload worked, then another step failed. The next runs find it taken.
        var failed = await RunAsync(context, state, folder.Path, succeeds: false);
        var next = await RunAsync(context, state, folder.Path);
        var sentByAPerson = beforeFilesWereRecorded ? null : await context.Ach.FileService.TransmitAsync(context.Ach.Files.Entries[0].ItemId, TestContext.Current.CancellationToken);

        // Assert
        Assert.Single(failed.Files);
        Assert.Empty(next.Files);
        Assert.Null(batch.DeliveredUtc);

        if (beforeFilesWereRecorded)
        {
            Assert.Equal((context.Banking.Now, "Nightly"), (batch.DeliveryStartedUtc, batch.DeliveredBy));
        }
        else
        {
            Assert.Equal(AchFileStatus.Transmitting, context.Ach.Files.Entries[0].Status);
            Assert.False(sentByAPerson.Succeeded);
        }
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

        // Assert
        var (user, message) = Assert.Single(sent);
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
        global::OrchardCore.Security.Permissions.Permission grant = null,
        bool succeeds = true,
        bool isPreview = false,
        Func<Task> beforeItSucceeds = null)
    {
        var log = new RecordingLogger<UnconfirmedAchFileNotifier>();
        var clock = new Mock<IClock>();

        clock.SetupGet(entry => entry.UtcNow).Returns(() => context.Banking.Now);

        var services = new ServiceCollection()
            .AddSingleton(TestSecurity.Granting(grant ?? DisbursementsPermissions.ManageDisbursements))
            .AddSingleton<IDisbursementBatchManager>(context.Batches)
            .AddSingleton<IDisbursementFileStore>(context.Files)
            .AddSingleton<IDisbursementService>(context.Service)
            .AddSingleton<IAchFileService>(context.Ach.FileService)
            .AddSingleton<ISourceAccessService>(new SourceAccessService([]))
            .AddSingleton(clock.Object)
            .AddSingleton(new UnconfirmedAchFileNotifier(log, RecipeRoundTrip.Localizer<UnconfirmedAchFileNotifier>()))
            .AddSingleton(provider => new DisbursementFileRecorder(provider, NullLogger<DisbursementFileRecorder>.Instance))
            .BuildServiceProvider();
        var output = new RecordingOutput();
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
            _ => { },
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
        public List<DataPipelineFile> Files { get; } = [];

        public override DataPipelinePort Port { get; } = new(DataPipelinePort.Output, "Files", DataPipelinePortKind.Files);

        public override bool IsConnected => true;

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
