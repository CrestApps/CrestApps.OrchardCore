using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json.Nodes;
using CrestApps.OrchardCore.Banking.AchOrigination;
using CrestApps.OrchardCore.Banking.AchOrigination.Models;
using CrestApps.OrchardCore.Banking.AchOrigination.Services;
using CrestApps.OrchardCore.Banking.Disbursements;
using CrestApps.OrchardCore.Banking.Disbursements.Controllers;
using CrestApps.OrchardCore.Banking.Disbursements.Deployments;
using CrestApps.OrchardCore.Banking.Disbursements.Models;
using CrestApps.OrchardCore.Banking.Disbursements.Recipes;
using CrestApps.OrchardCore.Banking.Disbursements.ViewModels;
using CrestApps.OrchardCore.Core.SourceAccess;
using CrestApps.OrchardCore.SourceAccess;
using CrestApps.OrchardCore.Tests.AchOrigination;
using CrestApps.OrchardCore.Tests.Checks;
using CrestApps.OrchardCore.Tests.Doubles;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Moq;
using OrchardCore.Deployment;
using OrchardCore.DisplayManagement;
using OrchardCore.DisplayManagement.ModelBinding;
using OrchardCore.DisplayManagement.Notify;
using OrchardCore.Environment.Extensions.Features;
using OrchardCore.Environment.Shell;
using OrchardCore.Recipes.Models;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Tests.Disbursements;

/// <summary>
/// The disbursements of a source are seen and acted on only by those the source allows: the list, the batches, the
/// export and every action by id; and the permissions on every path.
/// </summary>
public sealed class DisbursementsAuthorizationTests
{
    private const string PayStatement = "PayStatement";

    [Fact]
    public async Task Actions_OnADisbursementOfASourceThePersonMayNotSee_AreNotFound()
    {
        // Arrange
        var (context, _, groupA) = await SeedAsync();
        var disbursements = DisbursementsController(context, "lee");

        // Act + Assert
        Assert.IsType<NotFoundResult>(await disbursements.Cancel(groupA.ItemId, null));
        Assert.IsType<NotFoundResult>(await disbursements.IndexBulkPost([groupA.ItemId], new DisbursementsIndexViewModel { Options = new() { BulkAction = "Nacha" } }));
        Assert.Equal(DisbursementStatus.Pending, groupA.Status);
    }

    [Fact]
    public async Task Actions_OnADisbursementOfASourceThePersonMaySee_AreDone()
    {
        // Arrange
        var (context, _, groupA) = await SeedAsync();
        var disbursements = DisbursementsController(context, "pat");

        // Act
        var result = await disbursements.Cancel(groupA.ItemId, "Wrong amount");

        // Assert
        Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal(DisbursementStatus.Canceled, groupA.Status);
    }

    [Fact]
    public async Task Returns_WithoutManageAchReturns_IsForbidden()
    {
        // Arrange: a return closes payments, so managing disbursements alone is not enough.
        var context = new DisbursementsTestContext();
        var batches = BatchesController(context, "pat", DisbursementsPermissions.ManageDisbursements, DisbursementsConstants.Features.DirectDeposit);

        // Act + Assert
        Assert.IsType<ForbidResult>(await batches.Returns());
        Assert.IsType<ForbidResult>(await batches.ReturnsPost(new FormFile(new MemoryStream([1]), 0, 1, "file", "returns.ach")));
    }

    [Fact]
    public async Task ReturnsPost_TheSameFileTwice_SaysHowManyLinesWereThereBefore()
    {
        // Arrange
        var context = new DisbursementsTestContext();
        var origin = await context.OriginAsync();
        var payee = await context.PayeeAsync();
        var first = await context.AchAsync(origin, payee, 10m, "statement-a", "groupA");
        var second = await context.AchAsync(origin, payee, 20m, "statement-b", "groupA");
        var (batch, _) = await context.Service.CreateBatchAsync("Nacha", [first.ItemId, second.ItemId], new DateOnly(2026, 11, 16), TestContext.Current.CancellationToken);
        await context.Service.ReleaseBatchAsync(batch, TestContext.Current.CancellationToken);
        await context.SendFileAsync(batch);
        var batches = BatchesController(context, "pat", enabledFeatures: DisbursementsConstants.Features.DirectDeposit);
        var content = Encoding.ASCII.GetBytes(AchReturnFiles.Build(new AchReturnFiles.Line(first.TraceNumber, "R01", 1000), new AchReturnFiles.Line(second.TraceNumber, "R01", 2000)));
        Task<IActionResult> PostAsync() => batches.ReturnsPost(new FormFile(new MemoryStream(content), 0, content.Length, "file", "returns.ach"));

        // Act
        await PostAsync();
        var view = Assert.IsType<ViewResult>(await PostAsync());

        // Assert
        Assert.StartsWith("2 lines", Assert.Single(Assert.IsType<DisbursementReturnsViewModel>(view.Model).Result.Problems), StringComparison.Ordinal);
    }

    [Fact]
    public async Task ReturnsPost_AFileOfOnlyADishonoredReturn_TellsTheObserversItsProblem()
    {
        // Arrange
        var context = new DisbursementsTestContext();
        var ach = await context.AchAsync(await context.OriginAsync(), await context.PayeeAsync(), 10m, "statement-a", "groupA");
        var (batch, _) = await context.Service.CreateBatchAsync("Nacha", [ach.ItemId], new DateOnly(2026, 11, 16), TestContext.Current.CancellationToken);
        await context.Service.ReleaseBatchAsync(batch, TestContext.Current.CancellationToken);
        await context.SendFileAsync(batch);
        var batches = BatchesController(context, "pat", enabledFeatures: DisbursementsConstants.Features.DirectDeposit);
        var content = Encoding.ASCII.GetBytes(AchReturnFiles.Build(new AchReturnFiles.Line(ach.TraceNumber, "R61", 1000)));

        // Act
        var view = Assert.IsType<ViewResult>(await batches.ReturnsPost(new FormFile(new MemoryStream(content), 0, content.Length, "file", "returns.ach")));

        // Assert: the event that workflows start from holds the same one problem as the page.
        var told = Assert.Single(context.BatchObserver.Returns);
        var problem = Assert.Single(told.Problems);
        Assert.Contains($"R61 for trace number {ach.TraceNumber}", problem, StringComparison.Ordinal);
        Assert.Contains("dishonored return", problem, StringComparison.Ordinal);
        Assert.Equal(0, told.Returned);
        Assert.Equal([problem], Assert.IsType<DisbursementReturnsViewModel>(view.Model).Result.Problems);

        // The log keeps the problem, without the account number of the file's entry.
        var (level, message) = Assert.Single(context.Ach.ReturnLog.Entries);
        Assert.Equal(LogLevel.Warning, level);
        Assert.Contains(problem, message, StringComparison.Ordinal);
        Assert.DoesNotContain("123456789", message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task BatchActions_OnABatchHoldingASourceThePersonMayNotSee_AreNotFound()
    {
        // Arrange
        var (context, manual, groupA) = await SeedAsync();
        var (batch, _) = await context.Service.CreateBatchAsync("Nacha", [groupA.ItemId], new DateOnly(2026, 11, 16), TestContext.Current.CancellationToken);
        var batches = BatchesController(context, "lee");

        // Act + Assert
        Assert.IsType<NotFoundResult>(await batches.Release(batch.ItemId));
        Assert.IsType<NotFoundResult>(await batches.Cancel(batch.ItemId));
        Assert.IsType<NotFoundResult>(await batches.Settle(batch.ItemId));
        Assert.IsType<NotFoundResult>(await batches.Download(batch.ItemId));
        Assert.Equal(DisbursementBatchStatus.Open, batch.Status);
        Assert.NotNull(manual);
    }

    [Fact]
    public async Task Download_SendsTheBankFile_NeverCached()
    {
        // Arrange
        var (context, _, groupA) = await SeedAsync();
        var (batch, _) = await context.Service.CreateBatchAsync("Nacha", [groupA.ItemId], new DateOnly(2026, 11, 16), TestContext.Current.CancellationToken);
        await context.Service.ReleaseBatchAsync(batch, TestContext.Current.CancellationToken);
        context.ForgetFiles();
        var notifier = new RecordingNotifier();
        var batches = BatchesController(context, "pat", notifier: notifier);

        // Act: nothing can record the file while Direct Deposit is off, and it left the site before files were recorded.
        var waiting = await batches.Download(batch.ItemId);
        batch.DeliveredUtc = context.Banking.Now;
        var result = await batches.Download(batch.ItemId);

        // Assert
        Assert.IsType<RedirectToActionResult>(waiting);
        Assert.Equal(NotifyType.Warning, Assert.Single(notifier.Entries).Type);
        Assert.IsType<FileContentResult>(result);
        Assert.Equal("no-store", batches.Response.Headers.CacheControl.ToString());
    }

    [Fact]
    public async Task Download_OfABankFile_NeedsDownloadAchFiles_AndARecordedOneOpensItsOwnPage()
    {
        // Arrange
        var (context, _, groupA) = await SeedAsync();
        var (batch, _) = await context.Service.CreateBatchAsync("Nacha", [groupA.ItemId], new DateOnly(2026, 11, 16), TestContext.Current.CancellationToken);
        await context.Service.ReleaseBatchAsync(batch, TestContext.Current.CancellationToken);
        var withoutGrant = BatchesController(context, "pat", DisbursementsPermissions.ManageDisbursements);
        var batches = BatchesController(context, "pat");
        batches.HttpContext.RequestServices = new ServiceCollection().AddSingleton(context.Registrar).AddSingleton<IAchFileService>(context.Ach.FileService).BuildServiceProvider();

        // Act
        var refused = await withoutGrant.Download(batch.ItemId);
        var redirect = Assert.IsType<RedirectToActionResult>(await batches.Download(batch.ItemId));

        // Assert
        Assert.IsType<ForbidResult>(refused);
        Assert.Equal(("Download", "AchFiles"), (redirect.ActionName, redirect.ControllerName));
        Assert.True(redirect.PreserveMethod);
        Assert.Equal(Assert.Single(context.Ach.Files.Entries).ItemId, redirect.RouteValues!["id"]);
    }

    [Fact]
    public async Task Download_OfAFileALineOfTheBankMayBeAbout_OpensItsPage_WhichAsksFirst()
    {
        // Arrange: nobody downloaded the file or said that it was sent.
        var (context, _, groupA) = await SeedAsync();
        var (batch, _) = await context.Service.CreateBatchAsync("Nacha", [groupA.ItemId], new DateOnly(2026, 11, 16), TestContext.Current.CancellationToken);
        await context.Service.ReleaseBatchAsync(batch, TestContext.Current.CancellationToken);
        await context.ReturnAsync(groupA, "R01", access: new SourceAccessFilter([groupA.SourceKind], []), markSent: false);
        var batches = BatchesController(context, "pat");
        batches.HttpContext.RequestServices = new ServiceCollection().AddSingleton(context.Registrar).AddSingleton<IAchFileService>(context.Ach.FileService).BuildServiceProvider();

        // Act
        var redirect = Assert.IsType<RedirectToActionResult>(await batches.Download(batch.ItemId));

        // Assert
        Assert.Equal(("Details", "AchFiles", false), (redirect.ActionName, redirect.ControllerName, redirect.PreserveMethod));
    }

    [Theory]
    [InlineData("other file", "is in another bank file already")]
    [InlineData("not readable", "not a bank file")]
    public async Task Download_OfAWaitingBatchWhoseFileIsNotRecorded_GivesOutNothing_AndSaysWhy(string reason, string message)
    {
        // Arrange: released before files were recorded.
        var (context, _, groupA) = await SeedAsync();
        var (batch, _) = await context.Service.CreateBatchAsync("Nacha", [groupA.ItemId], new DateOnly(2026, 11, 16), TestContext.Current.CancellationToken);
        await context.Service.ReleaseBatchAsync(batch, TestContext.Current.CancellationToken);
        context.ForgetFiles();

        if (reason == "other file")
        {
            context.Ach.Entries.Entries.Add(new AchOriginatedEntry { ItemId = "other", FileId = "other", OwnerKind = DisbursementsConstants.AchOwnerKind, OwnerId = groupA.ItemId, TraceNumber = groupA.TraceNumber, Name = "Pat Doe", Amount = groupA.Amount });
        }
        else
        {
            context.Files.Files[batch.ItemId] = Encoding.ASCII.GetBytes("damaged");
        }

        var notifier = new RecordingNotifier();
        var batches = BatchesController(context, "pat", notifier: notifier);
        batches.HttpContext.RequestServices = new ServiceCollection().AddSingleton(context.Registrar).BuildServiceProvider();

        // Act
        var result = await batches.Download(batch.ItemId);

        // Assert
        Assert.Equal(nameof(DisbursementBatchesController.Index), Assert.IsType<RedirectToActionResult>(result).ActionName);
        using var said = new StringWriter();
        Assert.Single(notifier.Entries).Message.WriteTo(said, HtmlEncoder.Default);
        Assert.Contains(message, said.ToString(), StringComparison.Ordinal);
        Assert.Empty(context.Ach.Files.Entries);
    }

    [Theory]
    [InlineData("Nacha", "2026-11-16")]
    [InlineData("Manual", "2026-11-14")]
    public async Task Batching_WithoutADay_ArrivesOnTheNextDayMoneyCanMove(string provider, string expected)
    {
        // Arrange: today is a Friday. Banks are closed the day after it.
        var (context, manual, groupA) = await SeedAsync();
        var controller = DisbursementsController(context, "pat");
        var disbursement = provider == "Nacha" ? groupA : manual;
        disbursement.EffectiveDate = null;

        // Act
        await controller.IndexBulkPost([disbursement.ItemId], new DisbursementsIndexViewModel { Options = { BulkAction = provider } });

        // Assert
        Assert.Equal(DateOnly.ParseExact(expected, "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture), Assert.Single(context.BatchStore.Entries).EffectiveDate);
    }

    [Fact]
    public async Task Settle_WhileAReturnWaitsForAPerson_SaysHowManyWerePaid_AndWhatIsLeft()
    {
        // Arrange
        var context = new DisbursementsTestContext();
        var origin = await context.OriginAsync();
        var payee = await context.PayeeAsync();
        var first = await context.AchAsync(origin, payee, 10m, "statement-a", "groupA");
        var second = await context.AchAsync(origin, payee, 20m, "statement-b", "groupA");
        var (batch, _) = await context.Service.CreateBatchAsync("Nacha", [first.ItemId, second.ItemId], new DateOnly(2026, 11, 16), TestContext.Current.CancellationToken);
        await context.Service.ReleaseBatchAsync(batch, TestContext.Current.CancellationToken);
        await context.SendFileAsync(batch);
        await DisbursementSettleRaceTests.ImportAsync(context, new AchReturnFiles.Line(first.TraceNumber, "R01", 9999));
        var notifier = new RecordingNotifier();
        var batches = BatchesController(context, "pat", notifier: notifier);

        // Act
        await batches.Settle(batch.ItemId);

        // Assert
        var notice = Assert.Single(notifier.Entries);
        Assert.Equal(NotifyType.Warning, notice.Type);
        Assert.StartsWith("1 disbursement of the batch is recorded as paid", Assert.IsType<global::Microsoft.AspNetCore.Mvc.Localization.LocalizedHtmlString>(notice.Message).Name, StringComparison.Ordinal);
        Assert.Equal((DisbursementStatus.Submitted, DisbursementStatus.Settled, DisbursementBatchStatus.Released), (first.Status, second.Status, batch.Status));
    }

    [Fact]
    public async Task Actions_WithoutManageDisbursements_AreForbidden()
    {
        // Arrange
        var (context, manual, _) = await SeedAsync();
        var disbursements = DisbursementsController(context, "pat", DisbursementsPermissions.ViewDisbursements);
        var batches = BatchesController(context, "pat", DisbursementsPermissions.ViewDisbursements);

        // Act + Assert
        Assert.IsType<ForbidResult>(await disbursements.Cancel(manual.ItemId, null));
        Assert.IsType<ForbidResult>(await disbursements.Create());
        Assert.IsType<ForbidResult>(await batches.Release("any"));
        Assert.IsType<ForbidResult>(await batches.Download("any"));
    }

    [Fact]
    public async Task Export_WritesOnlyTheDisbursementsOfTheSourcesThePersonMaySee()
    {
        // Arrange
        var (context, manual, _) = await SeedAsync();

        // Act
        var step = await RecipeRoundTrip.ExportAsync(ExportSource(context, new HttpContextAccessor { HttpContext = new DefaultHttpContext { User = TestSecurity.User("lee") } }, new RecordingNotifier(), DisbursementsPermissions.ViewDisbursements), new DisbursementsDeploymentStep());

        // Assert
        var exported = step[DisbursementsRecipeStep.DisbursementsProperty]!.AsArray().Select(node => node!["itemId"]!.GetValue<string>()).ToList();
        Assert.Equal([manual.ItemId], exported);
        Assert.DoesNotContain("123456789", step.ToJsonString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Export_RunWithoutASignedInPerson_WritesOnlyTheDisbursementsNoSourceRestricts()
    {
        // Arrange
        var (context, manual, _) = await SeedAsync();

        // Act
        var step = await RecipeRoundTrip.ExportAsync(ExportSource(context, new HttpContextAccessor(), new RecordingNotifier()), new DisbursementsDeploymentStep());

        // Assert
        var exported = step[DisbursementsRecipeStep.DisbursementsProperty]!.AsArray().Select(node => node!["itemId"]!.GetValue<string>()).ToList();
        Assert.Equal([manual.ItemId], exported);
    }

    [Fact]
    public async Task Export_RunByAPersonWhoMayNotView_WritesNothing_AndSaysSo()
    {
        // Arrange
        var (context, _, _) = await SeedAsync();
        var notifier = new RecordingNotifier();
        var result = new DeploymentPlanResult(Mock.Of<IFileBuilder>(), new RecipeDescriptor());

        // Act
        await ExportSource(context, new HttpContextAccessor { HttpContext = new DefaultHttpContext { User = TestSecurity.User("pat") } }, notifier).ProcessDeploymentStepAsync(new DisbursementsDeploymentStep(), result);

        // Assert
        Assert.Empty(result.Steps);
        Assert.Contains(notifier.Entries, entry => entry.Type == NotifyType.Warning);
    }

    [Fact]
    public async Task RecipeStep_ImportsHistory_ThatIsNeverBatched()
    {
        // Arrange
        var context = new DisbursementsTestContext();
        var step = new JsonObject
        {
            ["name"] = DisbursementsConstants.RecipeStepName,
            [DisbursementsRecipeStep.DisbursementsProperty] = new JsonArray(new JsonObject
            {
                ["idempotencyKey"] = "legacy-1",
                ["payeeName"] = "Pat Doe",
                ["amount"] = 120.5,
                ["currency"] = "USD",
                ["method"] = "Ach",
                ["status"] = "Settled",
            }),
        };

        // Act
        var errors = await RecipeRoundTrip.RunAsync(new DisbursementsRecipeStep(context.Manager), step);
        var again = await RecipeRoundTrip.RunAsync(new DisbursementsRecipeStep(context.Manager), step);
        var imported = Assert.Single(context.Store.Entries);
        var (batch, _) = await context.Service.CreateBatchAsync("Manual", [imported.ItemId], new DateOnly(2026, 11, 16), TestContext.Current.CancellationToken);

        // Assert
        Assert.Empty(errors);
        Assert.Empty(again);
        Assert.True(imported.IsHistorical);
        Assert.Equal(DisbursementStatus.Settled, imported.Status);
        Assert.Null(batch);
    }

    // A manual payment (no source), and a pay statement deposit of employer group A, which Pat may see and Lee may not.
    private static async Task<(DisbursementsTestContext Context, Disbursement Manual, Disbursement GroupA)> SeedAsync()
    {
        var context = new DisbursementsTestContext();
        var origin = await context.OriginAsync();
        var payee = await context.PayeeAsync();
        var manual = (await context.Service.CreateAsync(new DisbursementRequest { PayeeName = "Kim", Amount = 5, Currency = "USD", Method = "Manual", IdempotencyKey = "m1" }, TestContext.Current.CancellationToken)).Disbursement;
        var groupA = await context.AchAsync(origin, payee, 100m, "statement-a", "groupA");

        return (context, manual, groupA);
    }

    private static SourceAccessService Access()
        => new([new FixedSourceAccess(PayStatement, new Dictionary<string, SourceAccessScope> { ["pat"] = SourceAccessScope.Of(["groupA"]) })]);

    private static DisbursementsDeploymentSource ExportSource(DisbursementsTestContext context, IHttpContextAccessor accessor, RecordingNotifier notifier, params Permission[] grants)
        => new(context.Store, Access(), accessor, TestSecurity.Granting(grants), notifier, new EchoHtmlLocalizer<DisbursementsDeploymentSource>());

    private static DisbursementsController DisbursementsController(DisbursementsTestContext context, string userName, Permission grant = null)
    {
        var updateModelAccessor = new Mock<IUpdateModelAccessor>();

        updateModelAccessor.SetupGet(accessor => accessor.ModelUpdater).Returns(Mock.Of<IUpdateModel>());

        var controller = new DisbursementsController(
            context.Manager,
            context.Store,
            context.Service,
            Access(),
            grant is null ? TestSecurity.Granting(DisbursementsPermissions.ManageDisbursements, DisbursementsPermissions.ViewDisbursements) : TestSecurity.Granting(grant),
            updateModelAccessor.Object,
            Mock.Of<IDisplayManager<Disbursement>>(),
            new RecordingNotifier(),
            context.Checks.LocalClock,
            new global::CrestApps.OrchardCore.Ach.Services.FederalReserveBankingCalendar(),
            new EchoHtmlLocalizer<DisbursementsController>(),
            RecipeRoundTrip.Localizer<DisbursementsController>());

        controller.ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext { User = TestSecurity.User(userName) } };
        controller.Url = Mock.Of<IUrlHelper>();

        return controller;
    }

    private static DisbursementBatchesController BatchesController(DisbursementsTestContext context, string userName, Permission grant = null, string enabledFeatures = null, RecordingNotifier notifier = null)
    {
        var features = new Mock<IShellFeaturesManager>();

        features.Setup(manager => manager.GetEnabledFeaturesAsync()).ReturnsAsync(new[] { enabledFeatures }.OfType<string>().Select(id => Mock.Of<IFeatureInfo>(feature => feature.Id == id)).ToArray());

        var controller = new DisbursementBatchesController(
            context.Batches,
            context.BatchStore,
            context.Service,
            context.Files,
            Access(),
            grant is null ? TestSecurity.Granting(DisbursementsPermissions.ManageDisbursements, DisbursementsPermissions.ViewDisbursements, AchOriginationPermissions.ManageAchReturns, AchOriginationPermissions.DownloadAchFiles) : TestSecurity.Granting(grant),
            features.Object,
            notifier ?? new RecordingNotifier(),
            new global::CrestApps.OrchardCore.Banking.Disbursements.Services.DisbursementFileRecorder(new ServiceCollection().BuildServiceProvider(), Microsoft.Extensions.Logging.Abstractions.NullLogger<global::CrestApps.OrchardCore.Banking.Disbursements.Services.DisbursementFileRecorder>.Instance),
            Mock.Of<IDisplayManager<DisbursementReturnsViewModel>>(),
            Mock.Of<IUpdateModelAccessor>(),
            new EchoHtmlLocalizer<DisbursementBatchesController>(),
            RecipeRoundTrip.Localizer<DisbursementBatchesController>());

        controller.ControllerContext = new ControllerContext
        {
            HttpContext = new DefaultHttpContext
            {
                User = TestSecurity.User(userName),
                RequestServices = new ServiceCollection().AddSingleton<IAchReturnService>(context.Ach.ReturnService).BuildServiceProvider(),
            },
        };
        controller.TempData = new TempDataDictionary(controller.HttpContext, Mock.Of<ITempDataProvider>());
        controller.Url = Mock.Of<IUrlHelper>();

        return controller;
    }
}
