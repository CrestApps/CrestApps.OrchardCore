using System.Security.Claims;
using CrestApps.OrchardCore.Reports.Designer;
using CrestApps.OrchardCore.Reports.Designer.Models;
using CrestApps.OrchardCore.Reports.Designer.Services;
using CrestApps.OrchardCore.Reports.Designer.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Localization;
using OrchardCore.Admin;
using OrchardCore.DisplayManagement;
using OrchardCore.DisplayManagement.Notify;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Reports.Controllers;

/// <summary>
/// Serves designed reports in the admin: the list of reports the user can see, running and exporting a report, and
/// deleting or cloning one.
/// </summary>
[Feature(ReportsConstants.BuilderFeature)]
[Admin]
public sealed class ReportDesignsController : Controller
{
    private readonly ReportDesignService _designService;
    private readonly ReportDesignHistoryService _history;
    private readonly DesignedReportPresenter _presenter;
    private readonly IAuthorizationService _authorizationService;
    private readonly INotifier _notifier;
    private readonly IHtmlLocalizer H;

    /// <summary>
    /// Initializes a new instance of the <see cref="ReportDesignsController"/> class.
    /// </summary>
    /// <param name="designService">The design service.</param>
    /// <param name="history">The service that keeps drafts and versions.</param>
    /// <param name="presenter">The report presenter.</param>
    /// <param name="authorizationService">The authorization service.</param>
    /// <param name="notifier">The notifier.</param>
    /// <param name="htmlLocalizer">The HTML localizer.</param>
    public ReportDesignsController(
        ReportDesignService designService,
        ReportDesignHistoryService history,
        DesignedReportPresenter presenter,
        IAuthorizationService authorizationService,
        INotifier notifier,
        IHtmlLocalizer<ReportDesignsController> htmlLocalizer)
    {
        _designService = designService;
        _history = history;
        _presenter = presenter;
        _authorizationService = authorizationService;
        _notifier = notifier;
        H = htmlLocalizer;
    }

    /// <summary>
    /// Lists the designed reports the user can run.
    /// </summary>
    /// <param name="q">The optional search text.</param>
    /// <param name="status">Which reports to list: empty for all, <c>published</c>, or <c>unpublished</c>.</param>
    /// <param name="shapeFactory">The shape factory that builds the status filter of the list.</param>
    /// <returns>The list page.</returns>
    [Admin("reports/designs", "ReportDesignsIndex")]
    public async Task<IActionResult> Index(string q, string status, [FromServices] IShapeFactory shapeFactory)
    {
        var model = new ReportDesignsIndexViewModel
        {
            CanDesign = await _authorizationService.AuthorizeAsync(User, ReportDesignerPermissions.ManageOwnReportDesigns),
            Search = q,
            Status = status is ReportDesignListStatus.Published or ReportDesignListStatus.Unpublished ? status : ReportDesignListStatus.All,
        };
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        var entries = new List<ReportDesignListEntry>();
        var drafts = new List<ReportDesignListEntry>();
        var groups = await _designService.GetGroupTreeAsync();

        // Every report and draft is authorized; the status filter and the search only narrow what the user may open.
        var showPublished = model.Status != ReportDesignListStatus.Unpublished;
        var showDrafts = model.Status != ReportDesignListStatus.Published;

        foreach (var design in await _designService.GetAllAsync())
        {
            var canView = await _authorizationService.AuthorizeAsync(User, ReportDesignerPermissions.ViewAllReportDesigns, design);
            var canEdit = await _authorizationService.AuthorizeAsync(User, ReportDesignerPermissions.ManageAllReportDesigns, design);

            var groupPath = groups.GetPathText(design.GroupId);

            if (canView && showPublished && Matches(q, design.DisplayText, groupPath))
            {
                entries.Add(new ReportDesignListEntry
                {
                    Design = design,
                    GroupPath = groupPath,
                    CanEdit = canEdit,
                    CanClone = model.CanDesign,
                    IsOwner = string.Equals(design.OwnerId, userId, StringComparison.Ordinal),
                });
            }
        }

        if (model.CanDesign)
        {
            foreach (var draft in await _history.ListUnpublishedAsync())
            {
                var canEdit = await _authorizationService.AuthorizeAsync(User, ReportDesignerPermissions.ManageAllReportDesigns, draft.Design);

                if (canEdit && showDrafts && Matches(q, draft.Design.DisplayText))
                {
                    drafts.Add(new ReportDesignListEntry
                    {
                        Design = draft.Design,
                        GroupPath = groups.GetPathText(draft.Design.GroupId),
                        CanEdit = true,
                        IsDraft = true,
                        IsOwner = string.Equals(draft.Design.OwnerId, userId, StringComparison.Ordinal),
                        ModifiedUtc = draft.ModifiedUtc,
                    });
                }
            }
        }

        if (!model.CanDesign && entries.Count == 0 && string.IsNullOrWhiteSpace(q) && model.Status == ReportDesignListStatus.All)
        {
            return Forbid();
        }

        // The admin-list tag builds a row per report, drafts first, in the layout (List or Grid) the site or the user
        // picked. Only a designer filters by status.
        model.List = new AdminListContext<ReportDesignListEntry>
        {
            Source = [.. drafts, .. entries],
        };

        if (model.CanDesign)
        {
            model.List.ToolbarActions = await shapeFactory.CreateAsync("ReportDesignsAdminListFilters", Arguments.From(new
            {
                model.Status,
                model.Search,
            }));
        }

        return View(model);
    }

    /// <summary>
    /// Runs a designed report.
    /// </summary>
    /// <param name="id">The report identifier.</param>
    /// <returns>The report page.</returns>
    [Admin("reports/designs/{id}", "ReportDesignsRun")]
    public async Task<IActionResult> Run(string id)
    {
        var design = await _designService.FindAsync(id);

        if (design is null)
        {
            // A report that was never published has nothing to run yet: send its editor back to the builder.
            var draft = await _history.FindUnpublishedAsync(id);

            if (draft is not null && await _authorizationService.AuthorizeAsync(User, ReportDesignerPermissions.ManageAllReportDesigns, draft.Design))
            {
                await _notifier.InformationAsync(H["This report is not published yet. Publish it to run it."]);

                return RedirectToRoute("ReportDesignerEdit", new { id });
            }

            return NotFound();
        }

        if (!await _authorizationService.AuthorizeAsync(User, ReportDesignerPermissions.ViewAllReportDesigns, design))
        {
            return Forbid();
        }

        var canEdit = await _authorizationService.AuthorizeAsync(User, ReportDesignerPermissions.ManageAllReportDesigns, design);
        var model = await _presenter.BuildAsync(
            design,
            Request.Query,
            canEdit || design.AllowExport,
            format => Url.RouteUrl("ReportDesignsExport", new { id = design.ItemId, format }),
            Url.RouteUrl("ReportDesignsRun", new { id = design.ItemId }),
            HttpContext.RequestAborted,
            ReportEventSource.Admin,
            User.Identity?.Name);

        model.EditUrl = canEdit ? Url.RouteUrl("ReportDesignerEdit", new { id = design.ItemId }) : null;

        return View(model);
    }

    /// <summary>
    /// Exports a designed report with the filter values in the query string.
    /// </summary>
    /// <param name="id">The report identifier.</param>
    /// <param name="format">The export format name.</param>
    /// <returns>The exported file.</returns>
    [Admin("reports/designs/{id}/export/{format?}", "ReportDesignsExport")]
    public async Task<IActionResult> Export(string id, string format)
    {
        var design = await _designService.FindAsync(id);

        if (design is null)
        {
            ReportTelemetry.RecordExport(ReportRunSources.Admin, null, ReportTelemetry.OutcomeNotFound);

            return NotFound();
        }

        if (!await _authorizationService.AuthorizeAsync(User, ReportDesignerPermissions.ViewAllReportDesigns, design))
        {
            ReportTelemetry.RecordExport(ReportRunSources.Admin, null, ReportTelemetry.OutcomeForbidden);

            return Forbid();
        }

        if (!design.AllowExport && !await _authorizationService.AuthorizeAsync(User, ReportDesignerPermissions.ManageAllReportDesigns, design))
        {
            // The format comes from the address, so it is tagged "other" rather than as typed.
            ReportTelemetry.RecordExport(ReportRunSources.Admin, null, ReportTelemetry.OutcomeForbidden);

            return Forbid();
        }

        var file = await _presenter.ExportAsync(design, Request.Query, format, HttpContext.RequestAborted, ReportEventSource.Admin, User.Identity?.Name);

        return file is null ? NotFound() : File(file.Content, file.ContentType, file.FileName);
    }

    /// <summary>
    /// Deletes a designed report with its share links, draft, and versions.
    /// </summary>
    /// <param name="id">The report identifier.</param>
    /// <returns>A redirect to the list.</returns>
    [HttpPost]
    [Admin("reports/designs/{id}/delete", "ReportDesignsDelete")]
    public async Task<IActionResult> Delete(string id)
    {
        var design = await _designService.FindAsync(id);

        if (design is null)
        {
            return NotFound();
        }

        if (!await _authorizationService.AuthorizeAsync(User, ReportDesignerPermissions.ManageAllReportDesigns, design))
        {
            return Forbid();
        }

        await _history.DeleteAsync(design, User);
        await _notifier.SuccessAsync(H["The report has been deleted."]);

        return RedirectToAction(nameof(Index));
    }

    /// <summary>
    /// Deletes a report that was never published.
    /// </summary>
    /// <param name="id">The report identifier.</param>
    /// <returns>A redirect to the list.</returns>
    [HttpPost]
    [Admin("reports/designs/drafts/{id}/delete", "ReportDesignsDeleteDraft")]
    public async Task<IActionResult> DeleteDraft(string id)
    {
        var draft = await _history.FindUnpublishedAsync(id);

        if (draft is null)
        {
            return NotFound();
        }

        if (!await _authorizationService.AuthorizeAsync(User, ReportDesignerPermissions.ManageAllReportDesigns, draft.Design))
        {
            return Forbid();
        }

        await _history.DeleteUnpublishedAsync(id, draft.Revision, force: true, User);
        await _notifier.SuccessAsync(H["The unpublished report has been deleted."]);

        return RedirectToAction(nameof(Index));
    }

    /// <summary>
    /// Copies a designed report into a new report owned by the user. Sharing is not copied.
    /// </summary>
    /// <param name="id">The report identifier.</param>
    /// <returns>A redirect to the designer of the copy.</returns>
    [HttpPost]
    [Admin("reports/designs/{id}/clone", "ReportDesignsClone")]
    public async Task<IActionResult> Clone(string id)
    {
        var design = await _designService.FindAsync(id);

        if (design is null)
        {
            return NotFound();
        }

        if (!await _authorizationService.AuthorizeAsync(User, ReportDesignerPermissions.ViewAllReportDesigns, design) ||
            !await _authorizationService.AuthorizeAsync(User, ReportDesignerPermissions.ManageOwnReportDesigns))
        {
            return Forbid();
        }

        var copy = new ReportDesign
        {
            DisplayText = string.Format(H["{0} (copy)"].Value, design.DisplayText),
            Description = design.Description,
            GroupId = design.GroupId,
            Query = design.Query,
            Visuals = design.Visuals,
            Containers = design.Containers,
            Queries = design.Queries,
            AllowExport = design.AllowExport,
            RunOnRequest = design.RunOnRequest,
        };

        var result = await _designService.SaveAsync(copy, null, User, canSharePublicly: false);

        if (!result.Saved)
        {
            await _notifier.ErrorAsync(H["The report could not be cloned."]);

            return RedirectToAction(nameof(Index));
        }

        await _notifier.SuccessAsync(H["The report has been cloned. The copy is not shared with anybody."]);

        return RedirectToRoute("ReportDesignerEdit", new { id = result.Id });
    }

    // Whether any of the texts contains the search, ignoring case; an empty search matches everything.
    private static bool Matches(string search, params string[] texts)
    {
        if (string.IsNullOrWhiteSpace(search))
        {
            return true;
        }

        var term = search.Trim();

        return texts.Any(text => text?.Contains(term, StringComparison.CurrentCultureIgnoreCase) == true);
    }
}
