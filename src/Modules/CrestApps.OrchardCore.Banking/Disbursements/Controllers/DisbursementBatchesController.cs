using System.Text;
using CrestApps.OrchardCore.Banking.AchOrigination;
using CrestApps.OrchardCore.Banking.AchOrigination.Models;
using CrestApps.OrchardCore.Banking.AchOrigination.Services;
using CrestApps.OrchardCore.Banking.DirectDeposit;
using CrestApps.OrchardCore.Banking.Disbursements.Core.Services;
using CrestApps.OrchardCore.Banking.Disbursements.Models;
using CrestApps.OrchardCore.Banking.Disbursements.Services;
using CrestApps.OrchardCore.Banking.Disbursements.ViewModels;
using CrestApps.OrchardCore.SourceAccess;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Localization;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Options;
using OrchardCore.Admin;
using OrchardCore.DisplayManagement;
using OrchardCore.DisplayManagement.ModelBinding;
using OrchardCore.DisplayManagement.Notify;
using OrchardCore.Environment.Shell;
using OrchardCore.Modules;
using OrchardCore.Navigation;

namespace CrestApps.OrchardCore.Banking.Disbursements.Controllers;

/// <summary>
/// Banking › Disbursement Batches: release a batch to its provider, download its bank file, settle or cancel it, and
/// import the bank's return and change file.
/// </summary>
[Admin]
[Feature(DisbursementsConstants.Features.Disbursements)]
public sealed class DisbursementBatchesController : Controller
{
    private const int MaxReturnFileBytes = 5 * 1024 * 1024;

    private readonly IDisbursementBatchManager _batches;
    private readonly IDisbursementBatchStore _batchStore;
    private readonly IDisbursementService _disbursementService;
    private readonly IDisbursementFileStore _files;
    private readonly ISourceAccessService _access;
    private readonly IAuthorizationService _authorizationService;
    private readonly IShellFeaturesManager _shellFeaturesManager;
    private readonly INotifier _notifier;
    private readonly DisbursementFileRecorder _fileRecorder;
    private readonly IDisplayManager<DisbursementReturnsViewModel> _returnsDisplayManager;
    private readonly IUpdateModelAccessor _updateModelAccessor;

    internal readonly IHtmlLocalizer H;
    internal readonly IStringLocalizer S;

    public DisbursementBatchesController(
        IDisbursementBatchManager batches,
        IDisbursementBatchStore batchStore,
        IDisbursementService disbursementService,
        IDisbursementFileStore files,
        ISourceAccessService access,
        IAuthorizationService authorizationService,
        IShellFeaturesManager shellFeaturesManager,
        INotifier notifier,
        DisbursementFileRecorder fileRecorder,
        IDisplayManager<DisbursementReturnsViewModel> returnsDisplayManager,
        IUpdateModelAccessor updateModelAccessor,
        IHtmlLocalizer<DisbursementBatchesController> htmlLocalizer,
        IStringLocalizer<DisbursementBatchesController> stringLocalizer)
    {
        _fileRecorder = fileRecorder;
        _returnsDisplayManager = returnsDisplayManager;
        _updateModelAccessor = updateModelAccessor;
        _batches = batches;
        _batchStore = batchStore;
        _disbursementService = disbursementService;
        _files = files;
        _access = access;
        _authorizationService = authorizationService;
        _shellFeaturesManager = shellFeaturesManager;
        _notifier = notifier;
        H = htmlLocalizer;
        S = stringLocalizer;
    }

    [Admin("banking/disbursement-batches", "DisbursementBatchesIndex")]
    public async Task<IActionResult> Index(
        DisbursementBatchesIndexViewModel filter,
        PagerParameters pagerParameters,
        [FromServices] IOptions<PagerOptions> pagerOptions,
        [FromServices] IShapeFactory shapeFactory)
    {
        if (!await _authorizationService.AuthorizeAsync(User, DisbursementsPermissions.ManageDisbursements))
        {
            return Forbid();
        }

        var pager = new Pager(pagerParameters, pagerOptions.Value);
        var access = await _access.GetFilterAsync(User, SourceAccessLevel.Manage, HttpContext.RequestAborted);

        // The store reads only the batches the person may act on, so the count and the pages agree.
        var (count, batches) = await _batchStore.ListPageAsync(
            Enum.TryParse<DisbursementBatchStatus>(filter.Status, out var status) ? status : null,
            access,
            pager.GetStartIndex(),
            pager.PageSize,
            HttpContext.RequestAborted);
        var routeData = new RouteData();

        if (!string.IsNullOrEmpty(filter.Status))
        {
            routeData.Values["Status"] = filter.Status;
        }

        // A batch that holds a disbursement of a source the person may not act on is not listed.
        filter.List = new AdminListContext<DisbursementBatch>
        {
            Source = batches.Where(access.Allows).ToList(),
            Pager = (IShape)await shapeFactory.PagerAsync(pager, count, routeData),
        };
        filter.CanImportReturns = await CanImportReturnsAsync();

        return View(filter);
    }

    [HttpPost]
    [Admin("banking/disbursement-batches/release/{id}", "DisbursementBatchesRelease")]
    public async Task<IActionResult> Release(string id)
    {
        if (!await _authorizationService.AuthorizeAsync(User, DisbursementsPermissions.ManageDisbursements))
        {
            return Forbid();
        }

        if (await FindManagedAsync(id) is not { } batch)
        {
            return NotFound();
        }

        var errors = await _disbursementService.ReleaseBatchAsync(batch, HttpContext.RequestAborted);

        if (errors.Count > 0)
        {
            foreach (var error in errors)
            {
                await _notifier.ErrorAsync(H["{0}", error]);
            }
        }
        else
        {
            var isSentByHand = _disbursementService.Providers.Any(provider => provider.Name == batch.Provider && provider.IsSentByHand);

            await _notifier.SuccessAsync(batch.HasFile
                ? isSentByHand
                    ? H["The batch was released. Download its bank file, send it to the bank, and mark the file sent."]
                    : H["The batch was released. Download its bank file and send it to the bank, or let a data pipeline deliver it."]
                : H["The batch was released."]);
        }

        return RedirectToAction(nameof(Index));
    }

    // A download is recorded, and keeps the site from sending the file: it is never a plain link.
    [HttpPost]
    [Admin("banking/disbursement-batches/download/{id}", "DisbursementBatchesDownload")]
    public async Task<IActionResult> Download(string id)
    {
        if (!await _authorizationService.AuthorizeAsync(User, DisbursementsPermissions.ManageDisbursements))
        {
            return Forbid();
        }

        if (await FindManagedAsync(id) is not { HasFile: true } batch)
        {
            return NotFound();
        }

        // The payments of a batch whose file was rejected may be in another one.
        if (batch.Status == DisbursementBatchStatus.Canceled)
        {
            await _notifier.WarningAsync(H["The batch's bank file was rejected or not sent, so it can't be downloaded."]);

            return RedirectToAction(nameof(Index));
        }

        if (batch.Provider == DisbursementsConstants.Providers.Nacha)
        {
            // A bank file holds full account numbers, wherever it is downloaded from.
            if (!await _authorizationService.AuthorizeAsync(User, AchOriginationPermissions.DownloadAchFiles))
            {
                return Forbid();
            }

            // A recorded file has its own history. Its page warns before one the bank may have is downloaded. A batch that
            // waits without a record gets one, so no pipeline sends the file after this download.
            var registrar = HttpContext.RequestServices.GetService<DisbursementBatchFileRegistrar>();
            var found = registrar is null ? null : await registrar.FindOrRegisterAsync(batch, HttpContext.RequestAborted);

            if (found?.File is { } recorded)
            {
                // The recorded file's own download is a post too, so the browser posts again, with the same token.
                return recorded.Status == AchFileStatus.Created && !await HttpContext.RequestServices.GetRequiredService<IAchFileService>().MayBeAtBankAsync(recorded, HttpContext.RequestAborted)
                    ? RedirectToActionPreserveMethod("Download", "AchFiles", new { id = recorded.ItemId })
                    : RedirectToAction("Details", "AchFiles", new { id = recorded.ItemId });
            }

            // Without a record, nothing would keep a pipeline from sending the file once more. Only a file that was sent or
            // settled before files were recorded is given out without one.
            if (DisbursementBatchFileRegistrar.CanRegister(batch))
            {
                await _notifier.WarningAsync(found switch
                {
                    null => H["The bank file was not downloaded. Turn on Direct Deposit first, so the download is recorded."],
                    { Errors.Count: > 0 } => H["The bank file was not downloaded. {0}", string.Join(" ", found.Errors)],
                    _ => H["The bank file can't be read on this site, so it was not downloaded."],
                });

                return RedirectToAction(nameof(Index));
            }
        }
        else
        {
            var provider = _disbursementService.Providers.FirstOrDefault(provider => provider.Name == batch.Provider);

            // While the feature that made the file is off, nothing says who may read it.
            if (provider is null || (provider.DownloadPermission is { } permission && !await _authorizationService.AuthorizeAsync(User, permission)))
            {
                return Forbid();
            }
        }

        if (await _files.ReadAsync(batch.ItemId, HttpContext.RequestAborted) is not { } file)
        {
            return NotFound();
        }

        // Recorded before the file is given out, so the next person is warned that the bank may have it.
        if (!await _disbursementService.RecordDownloadAsync(batch, HttpContext.RequestAborted))
        {
            await _notifier.WarningAsync(H["Something else is changing the batch. Try again in a moment."]);

            return RedirectToAction(nameof(Index));
        }

        // The file holds every payee's account number: never cached, and each download is recorded.
        Response.Headers.CacheControl = "no-store";
        await _fileRecorder.RecordAsync(batch, "downloaded", User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value, User.Identity?.Name);

        return File(file, "text/plain", batch.FileName ?? $"batch-{batch.ItemId}.txt");
    }

    // Only for a provider whose files people send to the bank: the others know when a file went.
    [HttpPost]
    [Admin("banking/disbursement-batches/sent/{id}", "DisbursementBatchesSent")]
    public async Task<IActionResult> MarkSent(string id)
    {
        if (!await _authorizationService.AuthorizeAsync(User, DisbursementsPermissions.ManageDisbursements))
        {
            return Forbid();
        }

        if (await FindManagedAsync(id) is not { } batch)
        {
            return NotFound();
        }

        if (await _disbursementService.MarkBatchSentAsync(batch, HttpContext.RequestAborted))
        {
            await _notifier.SuccessAsync(H["The bank file is recorded as sent. Mark the batch paid once the bank paid it."]);
        }
        else
        {
            await _notifier.ErrorAsync(H["The bank file of this batch can't be recorded as sent here."]);
        }

        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [Admin("banking/disbursement-batches/settle/{id}", "DisbursementBatchesSettle")]
    public async Task<IActionResult> Settle(string id)
    {
        if (!await _authorizationService.AuthorizeAsync(User, DisbursementsPermissions.ManageDisbursements))
        {
            return Forbid();
        }

        if (await FindManagedAsync(id) is not { } batch)
        {
            return NotFound();
        }

        var count = await _disbursementService.SettleBatchAsync(batch, HttpContext.RequestAborted);

        if (batch.Status == DisbursementBatchStatus.Released)
        {
            var reason = await _disbursementService.CheckSettleAsync(batch, HttpContext.RequestAborted) ?? S["Something else is changing it. Try again in a moment."].Value;

            await _notifier.WarningAsync(count > 0
                ? H.Plural(count, "1 disbursement of the batch is recorded as paid, and the batch stays open. {1}", "{0} disbursements of the batch are recorded as paid, and the batch stays open. {1}", reason)
                : H["The batch can't be marked paid yet. {0}", reason]);

            return RedirectToAction(nameof(Index));
        }

        await _notifier.SuccessAsync(H.Plural(count, "1 disbursement of the batch is recorded as paid.", "{0} disbursements of the batch are recorded as paid."));

        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [Admin("banking/disbursement-batches/cancel/{id}", "DisbursementBatchesCancel")]
    public async Task<IActionResult> Cancel(string id)
    {
        if (!await _authorizationService.AuthorizeAsync(User, DisbursementsPermissions.ManageDisbursements))
        {
            return Forbid();
        }

        if (await FindManagedAsync(id) is not { } batch)
        {
            return NotFound();
        }

        if (await _disbursementService.CancelBatchAsync(batch, HttpContext.RequestAborted))
        {
            await _notifier.SuccessAsync(H["The batch was cancelled. Its disbursements are pending again."]);
        }
        else
        {
            await _notifier.ErrorAsync(H["Only an open batch can be cancelled."]);
        }

        return RedirectToAction(nameof(Index));
    }

    // Only for a provider whose bank answers outside the site: the others record a refused file from the bank's own answer.
    [HttpPost]
    [Admin("banking/disbursement-batches/reject/{id}", "DisbursementBatchesReject")]
    public async Task<IActionResult> Reject(string id)
    {
        if (!await _authorizationService.AuthorizeAsync(User, DisbursementsPermissions.ManageDisbursements))
        {
            return Forbid();
        }

        if (await FindManagedAsync(id) is not { } batch)
        {
            return NotFound();
        }

        var byHand = _disbursementService.Providers.Any(provider => provider.Name == batch.Provider && provider.RecordsReturnsByHand);

        if (byHand && await _disbursementService.RejectBatchAsync(batch, S["The bank refused the file."], HttpContext.RequestAborted))
        {
            await _notifier.SuccessAsync(H["The batch is recorded as refused by the bank. None of its disbursements are paid."]);
        }
        else
        {
            await _notifier.ErrorAsync(H["This batch can't be recorded as refused by the bank here."]);
        }

        return RedirectToAction(nameof(Index));
    }

    [Admin("banking/disbursement-batches/returns", "DisbursementBatchesReturns")]
    public async Task<IActionResult> Returns()
    {
        if (!await _authorizationService.AuthorizeAsync(User, DisbursementsPermissions.ManageDisbursements) || !await CanImportReturnsAsync())
        {
            return Forbid();
        }

        return View(await ReturnsEditorAsync(new DisbursementReturnsViewModel()));
    }

    [HttpPost]
    [ActionName(nameof(Returns))]
    [Admin("banking/disbursement-batches/returns", "DisbursementBatchesReturns")]
    public async Task<IActionResult> ReturnsPost(IFormFile file)
    {
        if (!await _authorizationService.AuthorizeAsync(User, DisbursementsPermissions.ManageDisbursements) || !await CanImportReturnsAsync())
        {
            return Forbid();
        }

        if (file is null || file.Length == 0 || file.Length > MaxReturnFileBytes)
        {
            ModelState.AddModelError(nameof(file), S["Choose the bank's return file, 5 MB at most."]);

            return View(await ReturnsEditorAsync(new DisbursementReturnsViewModel()));
        }

        // Resolved here: the page is there without Direct Deposit, and then nothing imports returns.
        var returnService = HttpContext.RequestServices.GetRequiredService<IAchReturnService>();
        string text;

        using (var reader = new StreamReader(file.OpenReadStream(), Encoding.ASCII))
        {
            text = await reader.ReadToEndAsync(HttpContext.RequestAborted);
        }

        // Only the disbursements the person may act on; a correction of bank numbers also needs Manage bank accounts, and
        // waits in ACH returns for someone who may.
        var imported = await returnService.ImportAsync(new AchReturnImportRequest
        {
            Content = text,
            FileName = file.FileName,
            ApplyNotices = await _authorizationService.AuthorizeAsync(User, Banking.BankingPermissions.ManageBankAccounts),
            Access = await _access.GetFilterAsync(User, SourceAccessLevel.Manage, HttpContext.RequestAborted),
        }, HttpContext.RequestAborted);
        var result = new DisbursementImportResult { Returned = imported.Returned, Corrected = imported.Corrected, AccountsToCheck = imported.AccountsToCheck };

        if (imported.Pending > 0)
        {
            result.Problems.Add(S.Plural(
                imported.Pending,
                "1 notice of change waits in 'ACH returns' for someone who may manage bank accounts.",
                "{0} notices of change wait in 'ACH returns' for someone who may manage bank accounts."));
        }

        if (imported.AlreadyImported > 0)
        {
            result.Problems.Add(S.Plural(
                imported.AlreadyImported,
                "1 line of the file was imported before and changed nothing.",
                "{0} lines of the file were imported before and changed nothing."));
        }

        result.Problems.AddRange(imported.Problems);
        result.MoreProblems = imported.MoreProblems;

        return View(await ReturnsEditorAsync(new DisbursementReturnsViewModel { Result = result }));
    }

    private async Task<DisbursementReturnsViewModel> ReturnsEditorAsync(DisbursementReturnsViewModel model)
    {
        model.Editor = await _returnsDisplayManager.BuildEditorAsync(model, _updateModelAccessor.ModelUpdater, isNew: false);

        return model;
    }

    [HttpPost]
    [Admin("banking/disbursement-batches/reopen/{id}", "DisbursementBatchesReopen")]
    public async Task<IActionResult> Reopen(string id, string reason)
    {
        if (!await _authorizationService.AuthorizeAsync(User, DisbursementsPermissions.ManageDisbursements))
        {
            return Forbid();
        }

        if (await FindManagedAsync(id) is not { } batch)
        {
            return NotFound();
        }

        if (await _disbursementService.ReopenReleasingBatchAsync(batch, string.IsNullOrWhiteSpace(reason) ? S["Checked with the provider: nothing was sent."].Value : reason, HttpContext.RequestAborted))
        {
            await _notifier.SuccessAsync(H["The batch is open again. Release it to send it."]);
        }
        else
        {
            await _notifier.ErrorAsync(H["Only a batch left being sent can be reopened."]);
        }

        return RedirectToAction(nameof(Index));
    }

    private async Task<DisbursementBatch> FindManagedAsync(string id)
    {
        if (string.IsNullOrEmpty(id) || await _batches.FindByIdAsync(id) is not { } batch)
        {
            return null;
        }

        return (await _access.GetFilterAsync(User, SourceAccessLevel.Manage, HttpContext.RequestAborted)).Allows(batch) ? batch : null;
    }

    // A return closes a payment, so it needs the permission it needs under ACH returns.
    private async Task<bool> CanImportReturnsAsync()
        => await _authorizationService.AuthorizeAsync(User, AchOriginationPermissions.ManageAchReturns)
            && (await _shellFeaturesManager.GetEnabledFeaturesAsync()).Any(feature => feature.Id == DisbursementsConstants.Features.DirectDeposit);
}
