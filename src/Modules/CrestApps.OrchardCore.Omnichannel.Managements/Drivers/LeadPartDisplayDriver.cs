using CrestApps.Core.Services;
using CrestApps.OrchardCore.Omnichannel.Core;
using CrestApps.OrchardCore.Omnichannel.Core.Models;
using CrestApps.OrchardCore.Omnichannel.Managements.Services;
using CrestApps.OrchardCore.Omnichannel.Managements.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.Extensions.Localization;
using OrchardCore;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Display.ContentDisplay;
using OrchardCore.ContentManagement.Display.Models;
using OrchardCore.DisplayManagement.Views;

namespace CrestApps.OrchardCore.Omnichannel.Managements.Drivers;

internal sealed class LeadPartDisplayDriver : ContentPartDisplayDriver<LeadPart>
{
    private readonly INamedCatalog<LeadStatus> _statuses;
    private readonly LeadSourceProvider _sources;
    private readonly IContentManager _contentManager;
    private readonly IAuthorizationService _authorizationService;
    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly CrmRecordEditRules _rules;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="LeadPartDisplayDriver"/> class.
    /// </summary>
    /// <param name="statuses">The lead status catalog.</param>
    /// <param name="sources">The lead sources.</param>
    /// <param name="contentManager">The content manager.</param>
    /// <param name="authorizationService">The authorization service.</param>
    /// <param name="httpContextAccessor">The HTTP context accessor.</param>
    /// <param name="rules">The rules of the lead editor.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public LeadPartDisplayDriver(
        INamedCatalog<LeadStatus> statuses,
        LeadSourceProvider sources,
        IContentManager contentManager,
        IAuthorizationService authorizationService,
        IHttpContextAccessor httpContextAccessor,
        CrmRecordEditRules rules,
        IStringLocalizer<LeadPartDisplayDriver> stringLocalizer)
    {
        _statuses = statuses;
        _sources = sources;
        _contentManager = contentManager;
        _authorizationService = authorizationService;
        _httpContextAccessor = httpContextAccessor;
        _rules = rules;
        S = stringLocalizer;
    }

    public override IDisplayResult Display(LeadPart part, BuildPartDisplayContext context)
    {
        return Combine(
            Initialize<LeadPartViewModel>("LeadPart_SummaryAdmin", async model => await PopulateDisplayAsync(model, part, loadConvertedContact: false))
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Meta:4")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Status:15"),
            Initialize<LeadPartViewModel>("LeadPart_Converted", async model => await PopulateDisplayAsync(model, part, loadConvertedContact: true))
                .Location(OrchardCoreConstants.DisplayType.DetailAdmin, "Content:0")
                .RenderWhen(() => Task.FromResult(part.IsConverted)));
    }

    public override IDisplayResult Edit(LeadPart part, BuildPartEditorContext context)
    {
        if (part.IsConverted)
        {
            return Initialize<LeadPartViewModel>("LeadPart_Converted", async model => await PopulateDisplayAsync(model, part, loadConvertedContact: true))
                .Location("Parts:0");
        }

        return Initialize<LeadPartViewModel>(GetEditorShapeType(context), async model =>
        {
            model.StatusId = part.StatusId;
            model.Statuses = await GetStatusOptionsAsync(part.StatusId);
        }).Location("Parts:1");
    }

    public override async Task<IDisplayResult> UpdateAsync(LeadPart part, UpdatePartEditorContext context)
    {
        if (part.IsConverted)
        {
            // A converted lead is the record of what happened before it became a contact. Only someone allowed to
            // correct that record may save it, and even then its status and conversion stay as they were.
            var refusal = await _rules.CheckConvertedLeadAsync(part, _httpContextAccessor.HttpContext?.User);

            if (refusal is not null)
            {
                context.Updater.ModelState.AddModelError(Prefix, refusal);
            }

            return Edit(part, context);
        }

        var model = new LeadPartViewModel();

        await context.Updater.TryUpdateModelAsync(model, Prefix);

        var statusError = await _rules.SetLeadStatusAsync(part, model.StatusId);

        if (statusError is not null)
        {
            context.Updater.ModelState.AddModelError(Prefix + "." + nameof(model.StatusId), statusError);
        }

        return Edit(part, context);
    }

    private async Task PopulateDisplayAsync(LeadPartViewModel model, LeadPart part, bool loadConvertedContact)
    {
        model.Part = part;
        model.ContentItem = part.ContentItem;
        model.IsConverted = part.IsConverted;
        model.StatusId = part.StatusId;
        model.Rating = part.Rating.GetTrimmedText();
        model.SourceName = await _sources.GetNameAsync(part.Source.GetFirstContentItemId());
        model.ListName = part.ListName.GetTrimmedText();
        model.Company = part.Company.GetTrimmedText();

        var status = string.IsNullOrEmpty(part.StatusId)
            ? null
            : (await _statuses.GetAllAsync()).FirstOrDefault(entry => entry.ItemId == part.StatusId);

        if (status is not null)
        {
            model.Statuses = [new SelectListItem(status.Name, status.ItemId, true)];
        }

        // Only the converted notice shows the contact. The list row renders once per lead, so loading it there would
        // cost one query per converted lead on every page of the list.
        if (loadConvertedContact && part.IsConverted && !string.IsNullOrEmpty(part.ConvertedContactItemId))
        {
            model.ConvertedContact = await _contentManager.GetAsync(part.ConvertedContactItemId, VersionOptions.Latest);
        }
    }

    private async Task<IList<SelectListItem>> GetStatusOptionsAsync(string selectedId)
    {
        return (await _statuses.GetAllAsync())
            .Where(status => !status.IsConverted)
            .OrderBy(status => status.Order)
            .ThenBy(status => status.Name, StringComparer.OrdinalIgnoreCase)
            .Select(status => new SelectListItem(status.Name, status.ItemId, status.ItemId == selectedId))
            .ToList();
    }
}
