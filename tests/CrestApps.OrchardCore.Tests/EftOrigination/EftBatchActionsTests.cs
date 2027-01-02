using CrestApps.OrchardCore.Banking.Disbursements;
using CrestApps.OrchardCore.Banking.Disbursements.Controllers;
using CrestApps.OrchardCore.Banking.Disbursements.Models;
using CrestApps.OrchardCore.Banking.Disbursements.Services;
using CrestApps.OrchardCore.Banking.Disbursements.ViewModels;
using CrestApps.OrchardCore.Banking.EftOrigination;
using CrestApps.OrchardCore.Core.SourceAccess;
using CrestApps.OrchardCore.Tests.Doubles;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using OrchardCore.DisplayManagement;
using OrchardCore.DisplayManagement.ModelBinding;
using OrchardCore.DisplayManagement.Notify;
using OrchardCore.Environment.Shell;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Tests.EftOrigination;

/// <summary>
/// What people do by hand with an EFT batch: who may, and what is kept.
/// </summary>
public sealed class EftBatchActionsTests
{
    [Fact]
    public async Task EveryAction_WithoutManageDisbursements_IsForbidden()
    {
        // Arrange
        var (context, payment, batch) = await ReleasedAsync();
        var batches = Batches(context, DisbursementsPermissions.ViewDisbursements, EftOriginationPermissions.DownloadEftFiles);
        var disbursements = Disbursements(context, DisbursementsPermissions.ViewDisbursements);

        // Act + Assert
        Assert.IsType<ForbidResult>(await batches.Reject(batch.ItemId));
        Assert.IsType<ForbidResult>(await batches.Download(batch.ItemId));
        Assert.IsType<ForbidResult>(await batches.MarkSent(batch.ItemId));
        Assert.IsType<ForbidResult>(await disbursements.MarkReturned(payment.ItemId));
        Assert.IsType<ForbidResult>(await disbursements.MarkReturnedPost(payment.ItemId, new DisbursementReturnViewModel { Code = "905" }));
        Assert.Equal((DisbursementStatus.Submitted, DisbursementBatchStatus.Released), (payment.Status, batch.Status));
    }

    [Fact]
    public async Task Download_NeedsThePermissionOfTheProvider_AndIsRecorded()
    {
        // Arrange
        var (context, _, batch) = await ReleasedAsync();

        // Act
        var refused = await Batches(context, DisbursementsPermissions.ManageDisbursements).Download(batch.ItemId);
        var untouched = batch.DownloadedUtc;
        var file = await Batches(context, DisbursementsPermissions.ManageDisbursements, EftOriginationPermissions.DownloadEftFiles).Download(batch.ItemId);

        // Assert
        Assert.IsType<ForbidResult>(refused);
        Assert.Null(untouched);
        Assert.IsType<FileContentResult>(file);
        Assert.Equal(context.Banking.Now, batch.DownloadedUtc);
    }

    [Fact]
    public async Task Download_WhileTheFeatureThatMadeTheFileIsOff_IsForbidden()
    {
        // Arrange: nothing says who may read a file whose provider is gone.
        var (context, _, batch) = await ReleasedAsync();
        batch.Provider = "Gone";

        // Act + Assert
        Assert.IsType<ForbidResult>(await Batches(context, DisbursementsPermissions.ManageDisbursements, EftOriginationPermissions.DownloadEftFiles).Download(batch.ItemId));
    }

    [Fact]
    public async Task MarkReturned_KeepsWhatTheBankSaid_AndAsksForIt()
    {
        // Arrange
        var (context, payment, _) = await ReleasedAsync();
        var disbursements = Disbursements(context, DisbursementsPermissions.ManageDisbursements);

        // Act
        var empty = await disbursements.MarkReturnedPost(payment.ItemId, new DisbursementReturnViewModel { Code = " " });
        var asked = payment.Status;
        disbursements.ModelState.Clear();
        await disbursements.MarkReturnedPost(payment.ItemId, new DisbursementReturnViewModel { Code = " 905 ", Reason = "Account closed" });

        // Assert
        Assert.IsType<ViewResult>(empty);
        Assert.Equal(DisbursementStatus.Submitted, asked);
        Assert.Equal((DisbursementStatus.Returned, "905", "Account closed"), (payment.Status, payment.FailureCode, payment.FailureReason));
    }

    [Fact]
    public async Task ReturnsAndRefusals_OfAProviderThatReadsThemFromTheBank_AreNotRecordedByHand()
    {
        // Arrange
        var context = new EftOriginationTestContext();
        var payment = await context.Disbursements.AchAsync(await context.Disbursements.OriginAsync(), await context.Disbursements.PayeeAsync());
        payment.SourceKind = null;
        var (batch, _) = await context.Disbursements.Service.CreateBatchAsync(DisbursementsConstants.Providers.Nacha, [payment.ItemId], new DateOnly(2026, 11, 16), TestContext.Current.CancellationToken);
        await context.Disbursements.Service.ReleaseBatchAsync(batch, TestContext.Current.CancellationToken);

        // Act
        await Batches(context, DisbursementsPermissions.ManageDisbursements).Reject(batch.ItemId);
        await Disbursements(context, DisbursementsPermissions.ManageDisbursements).MarkReturnedPost(payment.ItemId, new DisbursementReturnViewModel { Code = "R01" });

        // Assert
        Assert.Equal((DisbursementStatus.Submitted, DisbursementBatchStatus.Released), (payment.Status, batch.Status));
    }

    [Fact]
    public async Task Batching_WithoutADay_TakesTheProvidersNextDay()
    {
        // Arrange: today is a Friday.
        var context = new EftOriginationTestContext();
        var payment = await context.DisburseAsync(await context.OriginAsync(), await context.PayeeAsync(), "1");

        // Act
        await Disbursements(context, DisbursementsPermissions.ManageDisbursements).IndexBulkPost([payment.ItemId], new DisbursementsIndexViewModel { Options = { BulkAction = DisbursementsConstants.Providers.Eft } });

        // Assert
        Assert.Equal(new DateOnly(2026, 11, 16), Assert.Single(context.Disbursements.BatchStore.Entries).EffectiveDate);
    }

    private static async Task<(EftOriginationTestContext Context, Disbursement Payment, DisbursementBatch Batch)> ReleasedAsync()
    {
        var context = new EftOriginationTestContext();
        var (payment, batch, errors) = await context.PayAsync(await context.OriginAsync(), "1");

        Assert.Empty(errors);

        return (context, payment, batch);
    }

    private static DisbursementsController Disbursements(EftOriginationTestContext context, params Permission[] grants)
    {
        var updateModelAccessor = new Mock<IUpdateModelAccessor>();

        updateModelAccessor.SetupGet(accessor => accessor.ModelUpdater).Returns(Mock.Of<IUpdateModel>());

        return new DisbursementsController(
            context.Disbursements.Manager,
            context.Disbursements.Store,
            context.Disbursements.Service,
            new SourceAccessService([]),
            TestSecurity.Granting(grants),
            updateModelAccessor.Object,
            Mock.Of<IDisplayManager<Disbursement>>(),
            new RecordingNotifier(),
            context.Disbursements.Checks.LocalClock,
            Mock.Of<IDisplayManager<DisbursementReturnViewModel>>(),
            new EchoHtmlLocalizer<DisbursementsController>(),
            RecipeRoundTrip.Localizer<DisbursementsController>())
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext { User = TestSecurity.User("pat") } },
            Url = Mock.Of<IUrlHelper>(),
        };
    }

    private static DisbursementBatchesController Batches(EftOriginationTestContext context, params Permission[] grants)
        => new(
            context.Disbursements.Batches,
            context.Disbursements.BatchStore,
            context.Disbursements.Service,
            context.Disbursements.Files,
            new SourceAccessService([]),
            TestSecurity.Granting(grants),
            Mock.Of<IShellFeaturesManager>(),
            new RecordingNotifier(),
            new DisbursementFileRecorder(new ServiceCollection().BuildServiceProvider(), NullLogger<DisbursementFileRecorder>.Instance),
            Mock.Of<IDisplayManager<DisbursementReturnsViewModel>>(),
            Mock.Of<IUpdateModelAccessor>(),
            new EchoHtmlLocalizer<DisbursementBatchesController>(),
            RecipeRoundTrip.Localizer<DisbursementBatchesController>())
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext { User = TestSecurity.User("pat") } },
            Url = Mock.Of<IUrlHelper>(),
        };
}
