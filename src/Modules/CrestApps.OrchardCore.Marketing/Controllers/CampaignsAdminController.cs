using CrestApps.OrchardCore.MailingLists;
using CrestApps.OrchardCore.Marketing.Models;
using CrestApps.OrchardCore.Marketing.Services;
using CrestApps.OrchardCore.Marketing.ViewModels;
using CrestApps.OrchardCore.Outreach;
using Fluid;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Localization;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Options;
using OrchardCore;
using OrchardCore.Admin;
using OrchardCore.DisplayManagement;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.ModelBinding;
using OrchardCore.DisplayManagement.Notify;
using OrchardCore.Liquid;
using OrchardCore.Modules;
using OrchardCore.Navigation;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.Marketing.Controllers;

/// <summary>
/// Commerce › Campaigns: emails to a segment's customers who accept marketing, or, while the Mailing Lists feature is on,
/// to a mailing list's subscribed members, sent now or at a time.
/// </summary>
[Admin("marketing/campaigns/{action}/{itemId?}", "Campaigns{action}")]
public sealed class CampaignsAdminController : Controller
{
    public const string DefaultBody = """
        <p>Hi {{ Customer.FirstName }},</p>
        <p>It's been a while! Here's what's new at {{ StoreName }}.</p>
        <p><a href="{{ UnsubscribeUrl }}">Unsubscribe</a> from these emails.</p>
        """;

    private readonly ICampaignStore _campaigns;
    private readonly ISegmentStore _segments;
    private readonly IOutreachAudienceProvider _mailingLists;
    private readonly CampaignService _campaignService;
    private readonly ISiteService _siteService;
    private readonly IAuthorizationService _authorizationService;
    private readonly INotifier _notifier;
    private readonly ILocalClock _localClock;
    private readonly IClock _clock;
    private readonly IDisplayManager<CampaignEditViewModel> _displayManager;
    private readonly IUpdateModelAccessor _updateModelAccessor;

    internal readonly IHtmlLocalizer H;
    internal readonly IStringLocalizer S;

    public CampaignsAdminController(
        ICampaignStore campaigns,
        ISegmentStore segments,
        IEnumerable<IOutreachAudienceProvider> audienceProviders,
        CampaignService campaignService,
        ISiteService siteService,
        IAuthorizationService authorizationService,
        INotifier notifier,
        ILocalClock localClock,
        IClock clock,
        IDisplayManager<CampaignEditViewModel> displayManager,
        IUpdateModelAccessor updateModelAccessor,
        IHtmlLocalizer<CampaignsAdminController> htmlLocalizer,
        IStringLocalizer<CampaignsAdminController> stringLocalizer)
    {
        _campaigns = campaigns;
        _segments = segments;
        // Mailing lists are an audience only while the Mailing Lists feature, which provides it, is on.
        _mailingLists = audienceProviders.FirstOrDefault(provider => string.Equals(provider.Name, MailingListsConstants.OutreachAudienceSource, StringComparison.Ordinal));
        _campaignService = campaignService;
        _siteService = siteService;
        _authorizationService = authorizationService;
        _notifier = notifier;
        _localClock = localClock;
        _clock = clock;
        _displayManager = displayManager;
        _updateModelAccessor = updateModelAccessor;
        H = htmlLocalizer;
        S = stringLocalizer;
    }

    [Admin("marketing/campaigns", "Campaigns")]
    public async Task<IActionResult> Index(string q, PagerParameters pagerParameters, [FromServices] IOptions<PagerOptions> pagerOptions, [FromServices] IShapeFactory shapeFactory)
    {
        if (!await _authorizationService.AuthorizeAsync(User, MarketingPermissions.ManageMarketing))
        {
            return Forbid();
        }

        var pager = new Pager(pagerParameters, pagerOptions.Value);
        var (count, campaigns) = await _campaigns.PageAsync(q, pager.GetStartIndex(), pager.PageSize, HttpContext.RequestAborted);
        var routeData = new RouteData();

        if (!string.IsNullOrWhiteSpace(q))
        {
            routeData.Values.TryAdd("q", q);
        }

        return View(new CampaignsIndexViewModel
        {
            Search = q,
            List = new AdminListContext<Campaign>
            {
                Source = campaigns,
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

        var model = await PopulateAsync(new CampaignEditViewModel { Body = DefaultBody }, campaign: null);
        model.Editor = await _displayManager.BuildEditorAsync(model, _updateModelAccessor.ModelUpdater, isNew: true);

        return View("Edit", model);
    }

    [HttpPost]
    [ActionName(nameof(Create))]
    public async Task<IActionResult> CreatePost(CampaignEditViewModel model, string submit)
    {
        if (!await _authorizationService.AuthorizeAsync(User, MarketingPermissions.ManageMarketing))
        {
            return Forbid();
        }

        var campaign = new Campaign { ItemId = IdGenerator.GenerateId(), CreatedUtc = _clock.UtcNow, CreatedBy = User.Identity?.Name };

        await PopulateAsync(model, campaign: null);
        model.Editor = await _displayManager.UpdateEditorAsync(model, _updateModelAccessor.ModelUpdater, isNew: true);

        if (!await ApplyAsync(model, campaign))
        {
            return View("Edit", model);
        }

        await _campaigns.CreateAsync(campaign);

        return await AfterSaveAsync(campaign, model, submit);
    }

    public async Task<IActionResult> Edit(string itemId)
    {
        if (!await _authorizationService.AuthorizeAsync(User, MarketingPermissions.ManageMarketing))
        {
            return Forbid();
        }

        if (await _campaigns.FindByIdAsync(itemId) is not { } campaign)
        {
            return NotFound();
        }

        var model = await PopulateAsync(new CampaignEditViewModel
        {
            Name = campaign.Name,
            AudienceKind = CampaignAudienceKinds.IsMailingList(campaign.AudienceKind) ? CampaignAudienceKinds.MailingList : CampaignAudienceKinds.Segment,
            SegmentId = campaign.SegmentId,
            MailingListId = campaign.MailingListId,
            SenderAddress = campaign.SenderAddress,
            Subject = campaign.Subject,
            Body = campaign.Body,
            ScheduledLocal = campaign.ScheduledUtc is { } scheduled ? (await _localClock.ConvertToLocalAsync(DateTime.SpecifyKind(scheduled, DateTimeKind.Utc))).DateTime : null,
        }, campaign);

        model.Editor = await _displayManager.BuildEditorAsync(model, _updateModelAccessor.ModelUpdater, isNew: false);

        return View(model);
    }

    [HttpPost]
    [ActionName(nameof(Edit))]
    public async Task<IActionResult> EditPost(string itemId, CampaignEditViewModel model, string submit, [FromServices] CampaignProgressReader progressReader)
    {
        if (!await _authorizationService.AuthorizeAsync(User, MarketingPermissions.ManageMarketing))
        {
            return Forbid();
        }

        if (await _campaigns.FindByIdAsync(itemId) is not { } campaign)
        {
            return NotFound();
        }

        // A campaign that's sending or sent only cancels.
        if (submit == "cancel")
        {
            // Read before canceling: the e-mails still waiting are then not sent, so they aren't counted as gone out. A sent
            // campaign cancels only while some still wait.
            var progress = await progressReader.GetAsync(campaign);

            if (await _campaignService.CancelAsync(campaign, HttpContext.RequestAborted))
            {
                await _notifier.InformationAsync(H["The campaign was canceled. {0} emails had gone out.", progress.Sent]);
            }

            return RedirectToAction(nameof(Edit), new { itemId });
        }

        if (campaign.Status is not (CampaignStatus.Draft or CampaignStatus.Scheduled))
        {
            return RedirectToAction(nameof(Edit), new { itemId });
        }

        await PopulateAsync(model, campaign);
        model.Editor = await _displayManager.UpdateEditorAsync(model, _updateModelAccessor.ModelUpdater, isNew: false);

        if (!await ApplyAsync(model, campaign))
        {
            return View(model);
        }

        // Saving a scheduled campaign keeps it a draft until it's sent again.
        campaign.Status = CampaignStatus.Draft;
        campaign.ModifiedUtc = _clock.UtcNow;
        await _campaigns.UpdateAsync(campaign);

        return await AfterSaveAsync(campaign, model, submit);
    }

    /// <summary>
    /// Renders the subject and body being written as a made-up recipient would get them, for the editor's live preview:
    /// Alex Sample, or, when <paramref name="previewAs"/> is <see cref="CampaignService.PreviewAsNoName"/>, someone
    /// who gave no name. Liquid that can't be parsed or rendered comes back as errors, not as a failed request.
    /// </summary>
    [HttpPost]
    public async Task<IActionResult> Preview(string subject, string body, string audienceKind, string previewAs, [FromServices] ILiquidTemplateManager liquidTemplateManager)
    {
        if (!await _authorizationService.AuthorizeAsync(User, MarketingPermissions.ManageMarketing))
        {
            return Forbid();
        }

        var errors = new List<string>();

        if (!string.IsNullOrEmpty(subject) && !liquidTemplateManager.Validate(subject, out var subjectErrors))
        {
            errors.AddRange(subjectErrors.Select(error => S["Subject: {0}", error].Value));
        }

        if (!string.IsNullOrEmpty(body) && !liquidTemplateManager.Validate(body, out var bodyErrors))
        {
            errors.AddRange(bodyErrors);
        }

        if (errors.Count > 0)
        {
            return BadRequest(new { errors });
        }

        var campaign = new Campaign
        {
            AudienceKind = CampaignAudienceKinds.IsMailingList(audienceKind) ? CampaignAudienceKinds.MailingList : CampaignAudienceKinds.Segment,
            Subject = subject,
            Body = body,
        };

        try
        {
            var withoutName = string.Equals(previewAs, CampaignService.PreviewAsNoName, StringComparison.OrdinalIgnoreCase);
            var (renderedSubject, html) = await _campaignService.RenderPreviewAsync(campaign, withoutName);

            return Json(new { subject = renderedSubject, html });
        }
        catch (Exception exception) when (exception is InvalidOperationException or ArgumentException or FormatException or ParseException)
        {
            return BadRequest(new { errors = new[] { exception.Message } });
        }
    }

    [HttpPost]
    public async Task<IActionResult> Delete(string itemId)
    {
        if (!await _authorizationService.AuthorizeAsync(User, MarketingPermissions.ManageMarketing))
        {
            return Forbid();
        }

        if (await _campaigns.FindByIdAsync(itemId) is not { } campaign)
        {
            return NotFound();
        }

        if (campaign.Status == CampaignStatus.Sending)
        {
            await _notifier.ErrorAsync(H["Cancel the campaign before deleting it."]);

            return RedirectToAction(nameof(Index));
        }

        await _campaigns.DeleteAsync(campaign);
        await _notifier.SuccessAsync(H["The campaign was deleted."]);

        return RedirectToAction(nameof(Index));
    }

    // "test" sends it to the test address and stays; "send" sends it now or at its time; "save" keeps it a draft.
    private async Task<IActionResult> AfterSaveAsync(Campaign campaign, CampaignEditViewModel model, string submit)
    {
        if (submit == "test")
        {
            var test = await _campaignService.SendTestAsync(campaign, model.TestEmail, HttpContext.RequestAborted);

            switch (test.Status)
            {
                case CampaignTestStatus.Sent:
                    await _notifier.SuccessAsync(H["A test was emailed to {0}.", model.TestEmail]);
                    break;
                case CampaignTestStatus.Queued:
                    await _notifier.InformationAsync(H["The test to {0} is queued. It goes out when the e-mail address has room within its sending limits.", model.TestEmail]);
                    break;
                default:
                    await _notifier.ErrorAsync(H["The test couldn't be emailed: {0}", test.Error ?? S["the e-mail address refused it."]]);
                    break;
            }
        }
        else if (submit == "send")
        {
            // A sending address that can't send bulk mail the way mailbox providers require, such as without the
            // one-click unsubscribe headers, is refused before anything changes.
            if (await _campaignService.BulkSendProblemAsync(campaign.SenderAddress, HttpContext.RequestAborted) is { } problem)
            {
                await _notifier.ErrorAsync(H["{0} It was saved as a draft.", problem]);
            }
            else
            {
                switch (await _campaignService.QueueSendAsync(campaign, HttpContext.RequestAborted))
                {
                    case CampaignSendStart.NotConfigured:
                        await _notifier.ErrorAsync(H["Campaigns need an e-mail address to send from and the site's base URL, for the unsubscribe link. It was saved as a draft."]);
                        break;

                    case CampaignSendStart.Scheduled:
                        await _notifier.SuccessAsync(H["The campaign is scheduled. It starts sending at its time."]);
                        break;

                    default:
                        await _notifier.SuccessAsync(H["The campaign is sending. It goes out in batches over the next minutes."]);
                        break;
                }
            }
        }
        else
        {
            await _notifier.SuccessAsync(H["The campaign was saved as a draft."]);
        }

        return RedirectToAction(nameof(Edit), new { itemId = campaign.ItemId });
    }

    private async Task<bool> ApplyAsync(CampaignEditViewModel model, Campaign campaign)
    {
        if (string.IsNullOrWhiteSpace(model.Name))
        {
            ModelState.AddModelError(nameof(model.Name), S["Name the campaign. Only staff see it."]);
        }

        // The address is kept as the e-mail channel knows it, so the campaign is sent from it as long as it exists.
        var sender = await _campaignService.FindSenderAddressAsync(model.SenderAddress);

        if (sender is null)
        {
            ModelState.AddModelError(nameof(model.SenderAddress), S["Choose the e-mail address the campaign is sent from."]);
        }

        var toList = CampaignAudienceKinds.IsMailingList(model.AudienceKind);

        if (toList)
        {
            // Only an enabled list, while the Mailing Lists feature is on, can be chosen.
            if (_mailingLists is null)
            {
                ModelState.AddModelError(nameof(model.AudienceKind), S["Campaigns go to a mailing list only while the 'Mailing lists' feature is on. Choose a segment."]);
            }
            else if (!await _mailingLists.CanSendAsync(User, HttpContext.RequestAborted))
            {
                ModelState.AddModelError(nameof(model.AudienceKind), S["You are not allowed to send to mailing lists. Choose a segment."]);
            }
            else if (string.IsNullOrEmpty(model.MailingListId) || await _mailingLists.FindAsync(model.MailingListId, HttpContext.RequestAborted) is not { IsAvailable: true })
            {
                ModelState.AddModelError(nameof(model.MailingListId), S["Choose the mailing list it goes to."]);
            }
        }
        else if (string.IsNullOrEmpty(model.SegmentId) || await _segments.FindByIdAsync(model.SegmentId) is null)
        {
            ModelState.AddModelError(nameof(model.SegmentId), S["Choose the segment it goes to."]);
        }

        if (string.IsNullOrWhiteSpace(model.Subject))
        {
            ModelState.AddModelError(nameof(model.Subject), S["Write the email's subject."]);
        }

        if (string.IsNullOrWhiteSpace(model.Body))
        {
            ModelState.AddModelError(nameof(model.Body), S["Write the email."]);
        }

        if (!ModelState.IsValid)
        {
            return false;
        }

        campaign.Name = model.Name.Trim();
        campaign.AudienceKind = toList ? CampaignAudienceKinds.MailingList : CampaignAudienceKinds.Segment;
        campaign.SegmentId = toList ? null : model.SegmentId;
        campaign.MailingListId = toList ? model.MailingListId : null;
        campaign.SenderAddress = sender.Value.Trim();
        campaign.Subject = model.Subject.Trim();
        campaign.Body = model.Body;
        campaign.ScheduledUtc = model.ScheduledLocal is { } local ? (await _localClock.ConvertToUtcAsync(local)) : null;

        return true;
    }

    private async Task<CampaignEditViewModel> PopulateAsync(CampaignEditViewModel model, Campaign campaign)
    {
        model.ItemId = campaign?.ItemId;
        model.Campaign = campaign;
        var senders = await _campaignService.ListSenderAddressesAsync();

        // A new campaign is sent from the business's only address, or its first one, until another is chosen.
        if (string.IsNullOrEmpty(model.SenderAddress) && campaign is null && senders.Count > 0)
        {
            model.SenderAddress = senders[0].Value;
        }

        model.CanEmail = senders.Count > 0;
        model.SenderAddresses = [.. senders.Select(endpoint => new SelectListItem(
            string.IsNullOrWhiteSpace(endpoint.DisplayText) || string.Equals(endpoint.DisplayText, endpoint.Value, StringComparison.OrdinalIgnoreCase)
                ? endpoint.Value
                : $"{endpoint.DisplayText} ({endpoint.Value})",
            endpoint.Value,
            string.Equals(endpoint.Value, model.SenderAddress, StringComparison.OrdinalIgnoreCase)))];
        model.HasBaseUrl = !string.IsNullOrWhiteSpace((await _siteService.GetSiteSettingsAsync()).BaseUrl);
        model.BulkSendProblem = await _campaignService.BulkSendProblemAsync(model.SenderAddress, HttpContext.RequestAborted);
        model.Segments = [.. (await _segments.ListAllAsync(HttpContext.RequestAborted)).Select(segment => new SelectListItem(segment.Name, segment.ItemId, segment.ItemId == model.SegmentId))];
        model.CanSendToMailingLists = _mailingLists is not null && await _mailingLists.CanSendAsync(User, HttpContext.RequestAborted);
        model.MailingLists = !model.CanSendToMailingLists
            ? []
            : [.. (await _mailingLists.ListAsync(HttpContext.RequestAborted)).Select(list => new SelectListItem(list.DisplayText, list.Id, list.Id == model.MailingListId))];

        return model;
    }
}
