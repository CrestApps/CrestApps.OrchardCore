using CrestApps.Core.Services;
using CrestApps.OrchardCore.Core.Controllers;
using CrestApps.OrchardCore.Diagnostics;
using CrestApps.OrchardCore.Invoicing.Core;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Invoicing.Services;
using CrestApps.OrchardCore.Invoicing.ViewModels;
using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Localization;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using OrchardCore;
using OrchardCore.Admin;
using OrchardCore.BackgroundTasks;
using OrchardCore.DisplayManagement;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.ModelBinding;
using OrchardCore.DisplayManagement.Notify;
using OrchardCore.DisplayManagement.Shapes;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Localization;
using OrchardCore.Modules;
using OrchardCore.Mvc.ModelBinding;
using OrchardCore.Security.Permissions;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.Invoicing.Billing;

/// <summary>
/// Commerce &gt; Billing Posting Rules: the automatic posting rules of billing review (plan M17).
/// </summary>
[Admin]
[Feature(InvoicingConstants.Features.Billing)]
public sealed class BillingPostingRulesController : CatalogAdminController<BillingPostingRule>
{
    public BillingPostingRulesController(
        ICatalogManager<BillingPostingRule> manager,
        IAuthorizationService authorizationService,
        IUpdateModelAccessor updateModelAccessor,
        IDisplayManager<BillingPostingRule> displayManager,
        INotifier notifier,
        IHtmlLocalizer<BillingPostingRulesController> htmlLocalizer,
        IStringLocalizer<BillingPostingRulesController> stringLocalizer)
        : base(manager, authorizationService, updateModelAccessor, displayManager, notifier, htmlLocalizer, stringLocalizer)
    {
    }

    /// <inheritdoc/>
    protected override Permission ManagePermission
        => InvoicingPermissions.ReviewBilling;

    /// <inheritdoc/>
    protected override LocalizedString CreateDisplayName
        => S["Posting rule"];

    /// <inheritdoc/>
    protected override LocalizedString NewDisplayName
        => S["New posting rule"];

    /// <inheritdoc/>
    protected override LocalizedHtmlString CreatedNotification
        => H["The posting rule has been added. It runs every hour."];

    /// <inheritdoc/>
    protected override LocalizedHtmlString UpdatedNotification
        => H["The posting rule has been updated."];

    /// <inheritdoc/>
    protected override LocalizedHtmlString DeletedNotification
        => H["The posting rule has been removed."];

    /// <inheritdoc/>
    protected override string GetName(BillingPostingRule entry)
        => entry?.Name;

    /// <summary>
    /// Lists the posting rules.
    /// </summary>
    [Admin("commerce/billing-posting-rules", "BillingPostingRulesIndex")]
    public Task<IActionResult> Index()
        => IndexAllAsync();

    /// <summary>
    /// Shows the editor of a new posting rule.
    /// </summary>
    [Admin("commerce/billing-posting-rules/create", "BillingPostingRulesCreate")]
    public Task<IActionResult> Create()
        => CreateAsync();

    /// <summary>
    /// Saves a new posting rule.
    /// </summary>
    [HttpPost]
    [ActionName(nameof(Create))]
    [Admin("commerce/billing-posting-rules/create", "BillingPostingRulesCreate")]
    public Task<IActionResult> CreatePost()
        => CreatePostAsync();

    /// <summary>
    /// Shows the editor of a posting rule.
    /// </summary>
    /// <param name="id">The rule's id.</param>
    [Admin("commerce/billing-posting-rules/edit/{id}", "BillingPostingRulesEdit")]
    public Task<IActionResult> Edit(string id)
        => EditAsync(id);

    /// <summary>
    /// Saves a posting rule.
    /// </summary>
    /// <param name="id">The rule's id.</param>
    [HttpPost]
    [ActionName(nameof(Edit))]
    [Admin("commerce/billing-posting-rules/edit/{id}", "BillingPostingRulesEdit")]
    public Task<IActionResult> EditPost(string id)
        => EditPostAsync(id);

    /// <summary>
    /// Deletes a posting rule.
    /// </summary>
    /// <param name="id">The rule's id.</param>
    [HttpPost]
    [Admin("commerce/billing-posting-rules/delete/{id}", "BillingPostingRulesDelete")]
    public Task<IActionResult> Delete(string id)
        => DeleteAsync(id);
}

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

/// <summary>
/// Each hour, runs the enabled posting rules of billing review: approves the waiting items of each rule's source and
/// posts them when the rule says so, up to the cut-off day of the settings, and returns deferred items whose day came.
/// </summary>
[BackgroundTask(
    Title = "Billing Posting Rules",
    Schedule = "40 * * * *",
    Description = "Approves and posts the billable items of the sources billing review trusts, and returns deferred items whose day came.",
    LockTimeout = 1_000,
    LockExpiration = 900_000)]
public sealed class BillingPostingRulesBackgroundTask : IBackgroundTask
{
    /// <inheritdoc/>
    public Task DoWorkAsync(IServiceProvider serviceProvider, CancellationToken cancellationToken)
        => BackgroundTaskTelemetry.RunAsync(
            nameof(BillingPostingRulesBackgroundTask),
            run => RunAsync(serviceProvider, run, cancellationToken),
            TimeSpan.FromMilliseconds(900_000));

    private static async Task RunAsync(IServiceProvider serviceProvider, MeasuredTaskRun run, CancellationToken cancellationToken)
    {
        var review = serviceProvider.GetRequiredService<IBillingReviewService>();
        var localClock = serviceProvider.GetRequiredService<ILocalClock>();
        var settings = await serviceProvider.GetRequiredService<ISiteService>().GetSettingsAsync<BillingReviewSettings>();
        var logger = serviceProvider.GetRequiredService<ILogger<BillingPostingRulesBackgroundTask>>();
        var today = DateOnly.FromDateTime((await localClock.GetLocalNowAsync()).DateTime);
        var approved = await review.ApplyPostingRulesAsync(today.AddDays(-Math.Max(0, settings.DefaultCutOffDays)), cancellationToken);

        if (approved == 0)
        {
            run.Skip();

            return;
        }

        run.AddItems(approved);

        if (logger.IsEnabled(LogLevel.Information))
        {
            logger.LogInformation("The billing posting rules approved {Count} items.", approved);
        }
    }
}
