using CrestApps.OrchardCore.Core.Models;
using CrestApps.OrchardCore.Core.Validation;
using CrestApps.OrchardCore.Skills.Core.Services;
using CrestApps.OrchardCore.Skills.Models;
using CrestApps.OrchardCore.Skills.Services;
using CrestApps.OrchardCore.Skills.ViewModels;
using CrestApps.OrchardCore.Users;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Localization;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Options;
using OrchardCore.Admin;
using OrchardCore.DisplayManagement;
using OrchardCore.DisplayManagement.ModelBinding;
using OrchardCore.DisplayManagement.Notify;
using OrchardCore.Modules;
using OrchardCore.Navigation;
using OrchardCore.Users;

namespace CrestApps.OrchardCore.Skills.Controllers;

/// <summary>
/// The required certifications: the list, the editor and the people each one applies to with their standing.
/// </summary>
public sealed class RequiredCertificationsController : Controller
{
    private readonly IAuthorizationService _authorizationService;
    private readonly IRequiredCertificationManager _requirementManager;
    private readonly ICertificationManager _certificationManager;
    private readonly ICertificationComplianceService _compliance;
    private readonly IDisplayManager<RequiredCertification> _displayManager;
    private readonly IUpdateModelAccessor _updateModelAccessor;
    private readonly ILocalClock _localClock;
    private readonly INotifier _notifier;

    internal readonly IHtmlLocalizer H;
    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="RequiredCertificationsController"/> class.
    /// </summary>
    /// <param name="authorizationService">The authorization service.</param>
    /// <param name="requirementManager">The required certification manager.</param>
    /// <param name="certificationManager">The certification manager.</param>
    /// <param name="compliance">The compliance service.</param>
    /// <param name="displayManager">The display manager of the requirement editor.</param>
    /// <param name="updateModelAccessor">The model updater accessor.</param>
    /// <param name="localClock">The local clock.</param>
    /// <param name="notifier">The notifier.</param>
    /// <param name="htmlLocalizer">The HTML localizer.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public RequiredCertificationsController(
        IAuthorizationService authorizationService,
        IRequiredCertificationManager requirementManager,
        ICertificationManager certificationManager,
        ICertificationComplianceService compliance,
        IDisplayManager<RequiredCertification> displayManager,
        IUpdateModelAccessor updateModelAccessor,
        ILocalClock localClock,
        INotifier notifier,
        IHtmlLocalizer<RequiredCertificationsController> htmlLocalizer,
        IStringLocalizer<RequiredCertificationsController> stringLocalizer)
    {
        _authorizationService = authorizationService;
        _requirementManager = requirementManager;
        _certificationManager = certificationManager;
        _compliance = compliance;
        _displayManager = displayManager;
        _updateModelAccessor = updateModelAccessor;
        _localClock = localClock;
        _notifier = notifier;
        H = htmlLocalizer;
        S = stringLocalizer;
    }

    /// <summary>
    /// Lists the required certifications.
    /// </summary>
    /// <param name="search">The text the name must contain.</param>
    /// <param name="pagerParameters">The pager parameters.</param>
    /// <param name="pagerOptions">The pager options.</param>
    /// <param name="shapeFactory">The shape factory.</param>
    /// <returns>The list.</returns>
    [Admin("required-certifications", "RequiredCertifications")]
    public async Task<IActionResult> Index(string search, PagerParameters pagerParameters, [FromServices] IOptions<PagerOptions> pagerOptions, [FromServices] IShapeFactory shapeFactory)
    {
        if (!await _authorizationService.AuthorizeAsync(User, SkillsPermissions.ManageSkills))
        {
            return Forbid();
        }

        var pager = new Pager(pagerParameters, pagerOptions.Value);
        var (count, requirements) = await _requirementManager.SearchAsync(search, pager.GetStartIndex(), pager.PageSize, HttpContext.RequestAborted);
        var rows = new List<RequiredCertificationRow>();
        var names = new Dictionary<string, string>(StringComparer.Ordinal);

        foreach (var requirement in requirements)
        {
            var certificationId = requirement.CertificationId ?? string.Empty;

            if (!names.TryGetValue(certificationId, out var name))
            {
                name = (await _certificationManager.FindByIdAsync(certificationId, HttpContext.RequestAborted))?.Name;
                names[certificationId] = name;
            }

            rows.Add(new RequiredCertificationRow { Requirement = requirement, CertificationName = name });
        }

        return View(new SkillsListViewModel
        {
            Search = search,
            List = new AdminListContext<RequiredCertificationRow>
            {
                Source = rows,
                Pager = await shapeFactory.PagerAsync(pager, count, new RouteValueDictionary { { "search", search } }),
            },
        });
    }

    /// <summary>
    /// Shows the editor of a new or existing requirement.
    /// </summary>
    /// <param name="id">The requirement id, or empty for a new one.</param>
    /// <returns>The editor.</returns>
    [Admin("required-certifications/edit/{id?}", "RequiredCertificationsEdit")]
    public async Task<IActionResult> Edit(string id)
    {
        if (!await _authorizationService.AuthorizeAsync(User, SkillsPermissions.ManageSkills))
        {
            return Forbid();
        }

        var isNew = string.IsNullOrEmpty(id);
        var requirement = isNew
            ? await _requirementManager.NewAsync()
            : await _requirementManager.FindByIdAsync(id);

        if (requirement is null)
        {
            return NotFound();
        }

        return View(new EditCatalogEntryViewModel
        {
            DisplayName = requirement.Name,
            Editor = await _displayManager.BuildEditorAsync(requirement, _updateModelAccessor.ModelUpdater, isNew),
        });
    }

    /// <summary>
    /// Saves a requirement, and records the day the people it applies to came under it when it counts days from it.
    /// </summary>
    /// <param name="id">The requirement id, or empty for a new one.</param>
    /// <returns>A redirect to the list, or the editor with its errors.</returns>
    [HttpPost]
    [ActionName(nameof(Edit))]
    [Admin("required-certifications/edit/{id?}", "RequiredCertificationsEdit")]
    public async Task<IActionResult> EditPost(string id)
    {
        if (!await _authorizationService.AuthorizeAsync(User, SkillsPermissions.ManageSkills))
        {
            return Forbid();
        }

        var isNew = string.IsNullOrEmpty(id);
        var requirement = isNew
            ? await _requirementManager.NewAsync()
            : await _requirementManager.FindByIdAsync(id);

        if (requirement is null)
        {
            return NotFound();
        }

        var displayName = requirement.Name;
        var editor = await _displayManager.UpdateEditorAsync(requirement, _updateModelAccessor.ModelUpdater, isNew);
        var isValid = await CatalogEntryValidation.ValidateAsync(_requirementManager, requirement, _updateModelAccessor.ModelUpdater, nameof(RequiredCertification), HttpContext.RequestAborted);

        if (!isValid || !ModelState.IsValid)
        {
            return View(new EditCatalogEntryViewModel
            {
                DisplayName = displayName,
                Editor = editor,
            });
        }

        if (isNew)
        {
            await _requirementManager.CreateAsync(requirement);
        }
        else
        {
            await _requirementManager.UpdateAsync(requirement);
        }

        // The daily check keeps the days up to date; recording them now gives the people under the requirement their due
        // day at once.
        if (_compliance is DefaultCertificationComplianceService compliance)
        {
            await compliance.RecordCoverageAsync(requirement, await TodayAsync(), HttpContext.RequestAborted);
        }

        await _notifier.SuccessAsync(H["The required certification has been saved."]);

        return RedirectToAction(nameof(Index));
    }

    /// <summary>
    /// Deletes a requirement. The certificates people hold are kept.
    /// </summary>
    /// <param name="id">The requirement id.</param>
    /// <returns>A redirect to the list.</returns>
    [HttpPost]
    [Admin("required-certifications/delete/{id}", "RequiredCertificationsDelete")]
    public async Task<IActionResult> Delete(string id)
    {
        if (!await _authorizationService.AuthorizeAsync(User, SkillsPermissions.ManageSkills))
        {
            return Forbid();
        }

        var requirement = await _requirementManager.FindByIdAsync(id);

        if (requirement is not null)
        {
            await _requirementManager.DeleteAsync(requirement);
            await _notifier.SuccessAsync(H["The required certification has been deleted."]);
        }

        return RedirectToAction(nameof(Index));
    }

    /// <summary>
    /// Lists the people a requirement applies to with their standing, the people who miss it first.
    /// </summary>
    /// <param name="id">The requirement id.</param>
    /// <param name="model">The filter.</param>
    /// <param name="pagerParameters">The pager parameters.</param>
    /// <param name="pagerOptions">The pager options.</param>
    /// <param name="shapeFactory">The shape factory.</param>
    /// <param name="userManager">The user manager.</param>
    /// <param name="displayNameProvider">The display name provider.</param>
    /// <returns>The list.</returns>
    [Admin("required-certifications/compliance/{id}", "RequiredCertificationsCompliance")]
    public async Task<IActionResult> Compliance(
        string id,
        CertificationComplianceViewModel model,
        PagerParameters pagerParameters,
        [FromServices] IOptions<PagerOptions> pagerOptions,
        [FromServices] IShapeFactory shapeFactory,
        [FromServices] UserManager<IUser> userManager,
        [FromServices] IDisplayNameProvider displayNameProvider)
    {
        if (!await _authorizationService.AuthorizeAsync(User, SkillsPermissions.ViewSkills))
        {
            return Forbid();
        }

        var requirement = await _requirementManager.FindByIdAsync(id);

        if (requirement is null)
        {
            return NotFound();
        }

        CertificationComplianceState? state = Enum.TryParse<CertificationComplianceState>(model.State, ignoreCase: true, out var parsed) ? parsed : null;
        var pager = new Pager(pagerParameters, pagerOptions.Value);
        var (_, everyone) = await _compliance.PageAsync(requirement.ItemId, null, 0, int.MaxValue, HttpContext.RequestAborted);
        var matching = state is null ? everyone : everyone.Where(standing => standing.State == state).ToArray();
        var rows = new List<CertificationComplianceRow>();

        foreach (var standing in matching.Skip(pager.GetStartIndex()).Take(pager.PageSize))
        {
            var user = await userManager.FindByIdAsync(standing.UserId);

            rows.Add(new CertificationComplianceRow
            {
                Standing = standing,
                UserName = user?.UserName,
                DisplayName = user is null ? standing.UserId : await displayNameProvider.GetAsync(user, HttpContext.RequestAborted),
            });
        }

        model.Requirement = requirement;
        model.State = state?.ToString();
        model.CertificationName = (await _certificationManager.FindByIdAsync(requirement.CertificationId, HttpContext.RequestAborted))?.Name;
        model.Counts = Enum.GetValues<CertificationComplianceState>().ToDictionary(value => value, value => everyone.Count(standing => standing.State == value));
        model.StateOptions =
        [
            new SelectListItem(S["Everyone"], string.Empty, state is null),
            new SelectListItem(S["Missing"], nameof(CertificationComplianceState.Missing), state == CertificationComplianceState.Missing),
            new SelectListItem(S["Due"], nameof(CertificationComplianceState.Due), state == CertificationComplianceState.Due),
            new SelectListItem(S["Expiring"], nameof(CertificationComplianceState.Expiring), state == CertificationComplianceState.Expiring),
            new SelectListItem(S["Held"], nameof(CertificationComplianceState.Met), state == CertificationComplianceState.Met),
        ];
        model.List = new AdminListContext<CertificationComplianceRow>
        {
            Source = rows,
            Pager = await shapeFactory.PagerAsync(pager, matching.Count, new RouteValueDictionary { { "state", model.State } }),
        };

        return View(model);
    }

    private async Task<DateOnly> TodayAsync()
        => DateOnly.FromDateTime((await _localClock.GetLocalNowAsync()).DateTime);
}
