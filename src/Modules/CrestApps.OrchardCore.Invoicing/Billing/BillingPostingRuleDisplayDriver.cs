using CrestApps.Core.Services;
using CrestApps.OrchardCore.Invoicing.Core;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Invoicing.Services;
using CrestApps.OrchardCore.Invoicing.ViewModels;
using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Options;
using OrchardCore;
using OrchardCore.DisplayManagement;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Shapes;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Localization;
using OrchardCore.Modules;
using OrchardCore.Mvc.ModelBinding;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Invoicing.Billing;

/// <summary>
/// Shows a posting rule in its list (List and Grid layouts), and its editor.
/// </summary>
public sealed class BillingPostingRuleDisplayDriver : DisplayDriver<BillingPostingRule>
{
    private static readonly LocalizationSource _postingRuleSource = LocalizationSource.Create<BillingPostingRuleDisplayDriver>("Posting rule");

    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly IAuthorizationService _authorizationService;
    private readonly BillableItemSourceOptions _sources;
    private readonly IStringLocalizerFactory _localizerFactory;

    internal readonly IStringLocalizer S;

    public BillingPostingRuleDisplayDriver(
        IHttpContextAccessor httpContextAccessor,
        IAuthorizationService authorizationService,
        IOptions<BillableItemSourceOptions> sources,
        IStringLocalizerFactory localizerFactory,
        IStringLocalizer<BillingPostingRuleDisplayDriver> stringLocalizer)
    {
        _httpContextAccessor = httpContextAccessor;
        _authorizationService = authorizationService;
        _sources = sources.Value;
        _localizerFactory = localizerFactory;
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public override Task<IDisplayResult> DisplayAsync(BillingPostingRule rule, BuildDisplayContext context)
    {
        if (context.DisplayType is not (OrchardCoreConstants.DisplayType.SummaryAdmin or OrchardCoreConstants.DisplayType.SummaryAdminGrid))
        {
            return Task.FromResult<IDisplayResult>(null);
        }

        if (context.Shape is Shape rowShape)
        {
            rowShape.Classes.Add("item");
            rowShape.Attributes["data-filter-value"] = (rule.Name ?? string.Empty).ToLowerInvariant();
        }

        return CombineAsync(
            View("BillingPostingRule_Fields_SummaryAdmin", rule)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Content:1")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Name:1"),
            View("BillingPostingRule_Tags_SummaryAdmin", rule)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Tags:5")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Details:5"),
            View("BillingPostingRule_Buttons_SummaryAdmin", rule).Location("Actions:5"),
            View("BillingPostingRule_ActionsMenu_SummaryAdmin", rule).Location("ActionsMenu:10"));
    }

    /// <inheritdoc/>
    public override IDisplayResult Edit(BillingPostingRule rule, BuildEditorContext context)
        => Initialize<BillingPostingRuleViewModel>("BillingPostingRuleFields_Edit", model =>
        {
            model.Name = rule.Name;
            model.Description = rule.Description;
            model.SourceType = rule.SourceType;
            model.MaximumAmount = rule.MaximumAmount;
            model.PostImmediately = rule.PostImmediately;
            model.Enabled = rule.Enabled;
            model.Sources = Sources(rule.SourceType);
        }).Location(l => l.Zone("Content", "1").Card(_postingRuleSource, "10"));

    /// <inheritdoc/>
    public override async Task<IDisplayResult> UpdateAsync(BillingPostingRule rule, UpdateEditorContext context)
    {
        var model = new BillingPostingRuleViewModel();

        await context.Updater.TryUpdateModelAsync(model, Prefix);

        rule.Name = model.Name?.Trim();
        rule.Description = string.IsNullOrWhiteSpace(model.Description) ? null : model.Description.Trim();
        rule.SourceType = model.SourceType?.Trim();
        rule.MaximumAmount = model.MaximumAmount;
        rule.Enabled = model.Enabled;

        // A rule that posts posts with its author's permission: only someone allowed to post billing saves one.
        var user = _httpContextAccessor.HttpContext?.User;

        if (model.PostImmediately && !await _authorizationService.AuthorizeAsync(user, InvoicingPermissions.PostBilling))
        {
            context.Updater.ModelState.AddModelError(Prefix, nameof(model.PostImmediately), S["Only someone allowed to post billing can save a rule that posts at once."]);
        }
        else
        {
            rule.PostImmediately = model.PostImmediately;
            rule.PostingAuthorizedByUserId = model.PostImmediately ? user?.FindFirstValue(ClaimTypes.NameIdentifier) : null;
        }

        return Edit(rule, context);
    }

    private List<SelectListItem> Sources(string selected)
    {
        var sources = _sources.Sources
            .Select(source => new SelectListItem(_localizerFactory.Localize(source.Value.Description ?? source.Value.DisplayName).Value, source.Key))
            .OrderBy(source => source.Text, StringComparer.CurrentCultureIgnoreCase)
            .ToList();

        if (!string.IsNullOrEmpty(selected) && !sources.Any(source => source.Value == selected))
        {
            sources.Add(new SelectListItem(selected, selected));
        }

        foreach (var source in sources)
        {
            source.Selected = source.Value == selected;
        }

        return sources;
    }
}
