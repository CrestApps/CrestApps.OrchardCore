using CrestApps.OrchardCore.Marketing.Models;
using CrestApps.OrchardCore.Marketing.Services;
using CrestApps.OrchardCore.Marketing.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Localization;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Options;
using OrchardCore;
using OrchardCore.Admin;
using OrchardCore.DisplayManagement;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.ModelBinding;
using OrchardCore.DisplayManagement.Notify;
using OrchardCore.Modules;
using OrchardCore.Navigation;

namespace CrestApps.OrchardCore.Marketing.Controllers;

/// <summary>
/// Commerce › Segments: groups of customers by what they've bought, for campaigns.
/// </summary>
[Admin("marketing/segments/{action}/{itemId?}", "Segments{action}")]
public sealed class SegmentsAdminController : Controller
{
    private readonly ISegmentStore _segments;
    private readonly CampaignService _campaigns;
    private readonly IAuthorizationService _authorizationService;
    private readonly INotifier _notifier;
    private readonly IClock _clock;
    private readonly IDisplayManager<Segment> _displayManager;
    private readonly IUpdateModelAccessor _updateModelAccessor;

    internal readonly IHtmlLocalizer H;
    internal readonly IStringLocalizer S;

    public SegmentsAdminController(
        ISegmentStore segments,
        CampaignService campaigns,
        IAuthorizationService authorizationService,
        INotifier notifier,
        IClock clock,
        IDisplayManager<Segment> displayManager,
        IUpdateModelAccessor updateModelAccessor,
        IHtmlLocalizer<SegmentsAdminController> htmlLocalizer,
        IStringLocalizer<SegmentsAdminController> stringLocalizer)
    {
        _segments = segments;
        _campaigns = campaigns;
        _authorizationService = authorizationService;
        _notifier = notifier;
        _clock = clock;
        _displayManager = displayManager;
        _updateModelAccessor = updateModelAccessor;
        H = htmlLocalizer;
        S = stringLocalizer;
    }

    [Admin("marketing/segments", "Segments")]
    public async Task<IActionResult> Index(string q, PagerParameters pagerParameters, [FromServices] IOptions<PagerOptions> pagerOptions, [FromServices] IShapeFactory shapeFactory)
    {
        if (!await _authorizationService.AuthorizeAsync(User, MarketingPermissions.ManageMarketing))
        {
            return Forbid();
        }

        var pager = new Pager(pagerParameters, pagerOptions.Value);
        var (count, segments) = await _segments.PageAsync(q, pager.GetStartIndex(), pager.PageSize, HttpContext.RequestAborted);
        var routeData = new RouteData();

        if (!string.IsNullOrWhiteSpace(q))
        {
            routeData.Values.TryAdd("q", q);
        }

        return View(new SegmentsIndexViewModel
        {
            Search = q,
            List = new AdminListContext<Segment>
            {
                Source = segments,
                Pager = (IShape)await shapeFactory.PagerAsync(pager, count, routeData),
            },
        });
    }

    public async Task<IActionResult> Create()
    {
        if (!await _authorizationService.AuthorizeAsync(User, MarketingPermissions.ManageMarketing))
        {
            return Forbid();
        }

        return View("Edit", new SegmentEditViewModel
        {
            Editor = await _displayManager.BuildEditorAsync(new Segment(), _updateModelAccessor.ModelUpdater, isNew: true),
        });
    }

    [HttpPost]
    [ActionName(nameof(Create))]
    public async Task<IActionResult> CreatePost()
    {
        if (!await _authorizationService.AuthorizeAsync(User, MarketingPermissions.ManageMarketing))
        {
            return Forbid();
        }

        var segment = new Segment { ItemId = IdGenerator.GenerateId(), CreatedUtc = _clock.UtcNow };
        var model = new SegmentEditViewModel
        {
            Editor = await _displayManager.UpdateEditorAsync(segment, _updateModelAccessor.ModelUpdater, isNew: true),
        };

        if (!ModelState.IsValid)
        {
            return View("Edit", model);
        }

        await _segments.CreateAsync(segment);
        await _notifier.SuccessAsync(H["The segment was added."]);

        return RedirectToAction(nameof(Edit), new { itemId = segment.ItemId });
    }

    public async Task<IActionResult> Edit(string itemId)
    {
        if (!await _authorizationService.AuthorizeAsync(User, MarketingPermissions.ManageMarketing))
        {
            return Forbid();
        }

        if (await _segments.FindByIdAsync(itemId) is not { } segment)
        {
            return NotFound();
        }

        return View(await PopulateAsync(new SegmentEditViewModel
        {
            Editor = await _displayManager.BuildEditorAsync(segment, _updateModelAccessor.ModelUpdater, isNew: false),
        }, segment));
    }

    [HttpPost]
    [ActionName(nameof(Edit))]
    public async Task<IActionResult> EditPost(string itemId)
    {
        if (!await _authorizationService.AuthorizeAsync(User, MarketingPermissions.ManageMarketing))
        {
            return Forbid();
        }

        if (await _segments.FindByIdAsync(itemId) is not { } segment)
        {
            return NotFound();
        }

        var model = new SegmentEditViewModel
        {
            Editor = await _displayManager.UpdateEditorAsync(segment, _updateModelAccessor.ModelUpdater, isNew: false),
        };

        if (!ModelState.IsValid)
        {
            return View(await PopulateAsync(model, segment));
        }

        segment.ModifiedUtc = _clock.UtcNow;
        await _segments.UpdateAsync(segment);
        await _notifier.SuccessAsync(H["The segment was saved."]);

        return RedirectToAction(nameof(Edit), new { itemId });
    }

    [HttpPost]
    public async Task<IActionResult> Delete(string itemId)
    {
        if (!await _authorizationService.AuthorizeAsync(User, MarketingPermissions.ManageMarketing))
        {
            return Forbid();
        }

        if (await _segments.FindByIdAsync(itemId) is not { } segment)
        {
            return NotFound();
        }

        await _segments.DeleteAsync(segment);
        await _notifier.SuccessAsync(H["The segment was deleted. Campaigns sent to it are kept."]);

        return RedirectToAction(nameof(Index));
    }

    // The counts the page shows above the editor: customers in the segment and those a campaign reaches.
    private async Task<SegmentEditViewModel> PopulateAsync(SegmentEditViewModel model, Segment segment)
    {
        model.ItemId = segment.ItemId;
        (model.Count, model.Reachable) = await _campaigns.CountAsync(segment, HttpContext.RequestAborted);

        return model;
    }
}
