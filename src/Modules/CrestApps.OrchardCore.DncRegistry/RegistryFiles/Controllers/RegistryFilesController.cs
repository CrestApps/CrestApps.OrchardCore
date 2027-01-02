using CrestApps.OrchardCore.Diagnostics;
using CrestApps.OrchardCore.DncRegistry.RegistryFiles.Models;
using CrestApps.OrchardCore.DncRegistry.RegistryFiles.Services;
using CrestApps.OrchardCore.DncRegistry.RegistryFiles.Drivers;
using CrestApps.OrchardCore.DncRegistry.RegistryFiles.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Localization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using OrchardCore.Admin;
using OrchardCore.BackgroundJobs;
using OrchardCore.DisplayManagement;
using OrchardCore.DisplayManagement.ModelBinding;
using OrchardCore.DisplayManagement.Notify;
using OrchardCore.Environment.Shell.Scope;
using OrchardCore.Modules;
using OrchardCore.Navigation;

namespace CrestApps.OrchardCore.DncRegistry.RegistryFiles.Controllers;

/// <summary>
/// The admin pages of the files of national do-not-call registries.
/// </summary>
[Admin]
[Feature(DncRegistryConstants.Features.RegistryFiles)]
public sealed class RegistryFilesController : Controller
{
    private const string JobName = "dnc_registry_files";

    // A registry's file for a dozen area codes is well under this; a larger one is uploaded area code by area code.
    private const long MaximumFileBytes = 1024L * 1024 * 1024;

    private static readonly string[] _countries = ["US", "CA"];

    private readonly IRegistryFileManager _files;
    private readonly IAuthorizationService _authorizationService;
    private readonly INotifier _notifier;

    internal readonly IHtmlLocalizer H;

    /// <summary>
    /// Initializes a new instance of the <see cref="RegistryFilesController"/> class.
    /// </summary>
    /// <param name="files">The registry files.</param>
    /// <param name="authorizationService">The authorization service.</param>
    /// <param name="notifier">The notifier.</param>
    /// <param name="htmlLocalizer">The HTML localizer.</param>
    public RegistryFilesController(
        IRegistryFileManager files,
        IAuthorizationService authorizationService,
        INotifier notifier,
        IHtmlLocalizer<RegistryFilesController> htmlLocalizer)
    {
        _files = files;
        _authorizationService = authorizationService;
        _notifier = notifier;
        H = htmlLocalizer;
    }

    /// <summary>
    /// Shows the site's copies and the files they were built from.
    /// </summary>
    /// <param name="pagerParameters">The page to show.</param>
    /// <param name="pagerOptions">The pager options.</param>
    /// <param name="shapeFactory">The shape factory.</param>
    /// <param name="localClock">The reader's clock.</param>
    /// <returns>The page.</returns>
    [Admin("dnc-registry/files", "DncRegistryFilesIndex")]
    public async Task<IActionResult> Index(
        PagerParameters pagerParameters,
        [FromServices] IOptions<PagerOptions> pagerOptions,
        [FromServices] IShapeFactory shapeFactory,
        [FromServices] ILocalClock localClock)
    {
        if (!await _authorizationService.AuthorizeAsync(User, DncRegistryPermissions.ManageDncRegistrySettings))
        {
            return Forbid();
        }

        var pager = new Pager(pagerParameters, pagerOptions.Value);
        var (files, count) = await _files.PageAsync(pager.GetStartIndex(), pager.PageSize, HttpContext.RequestAborted);
        var copies = new List<RegistryCopy>();

        foreach (var country in _countries)
        {
            if (await _files.GetCopyAsync(country, HttpContext.RequestAborted) is { } copy)
            {
                copies.Add(copy);
            }
        }

        return View(new RegistryFilesIndexViewModel
        {
            Copies = copies,
            Today = DateOnly.FromDateTime((await localClock.GetLocalNowAsync()).DateTime),
            List = new AdminListContext<RegistryFile>
            {
                Source = files,
                Pager = await shapeFactory.PagerAsync(pager, count),
            },
        });
    }

    /// <summary>
    /// Shows the form that uploads a file.
    /// </summary>
    /// <param name="displayManager">Renders the form.</param>
    /// <param name="updateModelAccessor">The update model accessor.</param>
    /// <returns>The page.</returns>
    [Admin("dnc-registry/files/upload", "DncRegistryFilesUpload")]
    public async Task<IActionResult> Upload(
        [FromServices] IDisplayManager<RegistryFileUploadViewModel> displayManager,
        [FromServices] IUpdateModelAccessor updateModelAccessor)
    {
        if (!await _authorizationService.AuthorizeAsync(User, DncRegistryPermissions.ManageDncRegistrySettings))
        {
            return Forbid();
        }

        var model = new RegistryFileUploadViewModel { Country = "US" };
        model.Editor = await displayManager.BuildEditorAsync(model, updateModelAccessor.ModelUpdater, isNew: true);

        return View(model);
    }

    /// <summary>
    /// Takes in an uploaded file.
    /// </summary>
    /// <param name="displayManager">Reads the form.</param>
    /// <param name="updateModelAccessor">The update model accessor.</param>
    /// <returns>The list, or the form with what is wrong.</returns>
    [HttpPost]
    [ActionName(nameof(Upload))]
    [RequestSizeLimit(MaximumFileBytes)]
    [RequestFormLimits(MultipartBodyLengthLimit = MaximumFileBytes)]
    [Admin("dnc-registry/files/upload", "DncRegistryFilesUpload")]
    public async Task<IActionResult> UploadPost(
        [FromServices] IDisplayManager<RegistryFileUploadViewModel> displayManager,
        [FromServices] IUpdateModelAccessor updateModelAccessor)
    {
        if (!await _authorizationService.AuthorizeAsync(User, DncRegistryPermissions.ManageDncRegistrySettings))
        {
            return Forbid();
        }

        var model = new RegistryFileUploadViewModel();
        model.Editor = await displayManager.UpdateEditorAsync(model, updateModelAccessor.ModelUpdater, isNew: true);

        if (!ModelState.IsValid)
        {
            return View(nameof(Upload), model);
        }

        await using var content = model.File.OpenReadStream();
        await _files.AddAsync(new RegistryFile
        {
            Country = model.Country,
            Kind = model.Kind,
            DownloadedOn = model.DownloadedOn.Value,
            AreaCodes = model.Kind == RegistryFileKind.Full ? RegistryFileUploadDisplayDriver.ReadAreaCodes(model.AreaCodes) : [],
            ExpectedRecords = model.ExpectedRecords,
            FileName = Path.GetFileName(model.File.FileName),
        }, content, HttpContext.RequestAborted);

        ReadAfterRequest();

        await _notifier.SuccessAsync(H["The file is uploaded. Its numbers are read in the background."]);

        return RedirectToAction(nameof(Index));
    }

    private static void ReadAfterRequest()
    {
        var traceParent = TraceContextPropagation.Capture();

        // After the request's own changes are saved, so that the job finds the file.
        ShellScope.AddDeferredTask(_ => HttpBackgroundJob.ExecuteAfterEndOfRequestAsync(
            JobName,
            traceParent,
            static (scope, parent) => DeferredWork.RunAsync(
                JobName,
                parent,
                scope,
                static jobScope => jobScope.ServiceProvider.GetRequiredService<IRegistryFileManager>().ProcessAsync())));
    }
}
