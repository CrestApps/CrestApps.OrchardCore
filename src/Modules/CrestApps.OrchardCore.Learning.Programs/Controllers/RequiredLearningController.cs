using CrestApps.OrchardCore.FileStorage;
using CrestApps.OrchardCore.Learning.Core.Services;
using CrestApps.OrchardCore.Learning.Programs.Core;
using CrestApps.OrchardCore.Learning.Programs.Models;
using CrestApps.OrchardCore.Learning.Programs.Services;
using CrestApps.OrchardCore.Learning.Programs.ViewModels;
using CrestApps.OrchardCore.Users;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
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

namespace CrestApps.OrchardCore.Learning.Programs.Controllers;

/// <summary>
/// Required learning rules: the list, the editor, who a rule covers, the people under it, exemptions and Run now.
/// </summary>
[Feature(ProgramsConstants.Features.RequiredLearning)]
public sealed class RequiredLearningController : Controller
{
    private const long MaxEvidenceBytes = 10 * 1024 * 1024;

    private readonly IAuthorizationService _authorizationService;
    private readonly IRequiredLearningService _requiredLearning;
    private readonly RequiredLearningAdmin _admin;
    private readonly IEnumerable<IRequiredLearningTarget> _targets;
    private readonly IUserAudienceService _audiences;
    private readonly LearnerUserLookup _users;
    private readonly ILocalClock _localClock;
    private readonly INotifier _notifier;
    private readonly IDisplayManager<RequiredLearningEditViewModel> _editDisplayManager;
    private readonly IDisplayManager<RequiredLearningExemptViewModel> _exemptDisplayManager;
    private readonly IUpdateModelAccessor _updateModelAccessor;

    internal readonly IHtmlLocalizer H;
    internal readonly IStringLocalizer S;

    public RequiredLearningController(
        IAuthorizationService authorizationService,
        IRequiredLearningService requiredLearning,
        RequiredLearningAdmin admin,
        IEnumerable<IRequiredLearningTarget> targets,
        IUserAudienceService audiences,
        LearnerUserLookup users,
        ILocalClock localClock,
        INotifier notifier,
        IDisplayManager<RequiredLearningEditViewModel> editDisplayManager,
        IDisplayManager<RequiredLearningExemptViewModel> exemptDisplayManager,
        IUpdateModelAccessor updateModelAccessor,
        IHtmlLocalizer<RequiredLearningController> htmlLocalizer,
        IStringLocalizer<RequiredLearningController> stringLocalizer)
    {
        _authorizationService = authorizationService;
        _requiredLearning = requiredLearning;
        _admin = admin;
        _targets = targets;
        _audiences = audiences;
        _users = users;
        _localClock = localClock;
        _notifier = notifier;
        _editDisplayManager = editDisplayManager;
        _exemptDisplayManager = exemptDisplayManager;
        _updateModelAccessor = updateModelAccessor;
        H = htmlLocalizer;
        S = stringLocalizer;
    }

    /// <summary>
    /// Lists the rules.
    /// </summary>
    [HttpGet]
    [Admin("learning/required", "RequiredLearning")]
    public async Task<IActionResult> Index(string search)
    {
        if (!await _authorizationService.AuthorizeAsync(User, LearningProgramsPermissions.ManageRequiredLearning))
        {
            return Forbid();
        }

        var rules = (await _requiredLearning.ListAsync(HttpContext.RequestAborted))
            .Where(rule => string.IsNullOrWhiteSpace(search) || rule.Name?.Contains(search.Trim(), StringComparison.OrdinalIgnoreCase) == true)
            .OrderBy(rule => rule.Name, StringComparer.CurrentCultureIgnoreCase)
            .ToList();

        return View(new RequiredLearningListViewModel
        {
            Search = search,
            List = new AdminListContext<LearningRequirement> { Source = rules },
        });
    }

    /// <summary>
    /// Shows the editor of a new or existing rule.
    /// </summary>
    [HttpGet]
    [Admin("learning/required/edit/{id?}", "RequiredLearningEdit")]
    public async Task<IActionResult> Edit(string id)
    {
        if (!await _authorizationService.AuthorizeAsync(User, LearningProgramsPermissions.ManageRequiredLearning))
        {
            return Forbid();
        }

        var model = new RequiredLearningEditViewModel { TargetKind = ProgramsConstants.TargetKinds.Course };

        if (!string.IsNullOrEmpty(id))
        {
            var rule = await _requiredLearning.FindByIdAsync(id, HttpContext.RequestAborted);

            if (rule is null)
            {
                return NotFound();
            }

            var values = await _admin.DescribeAsync(rule);

            model = new RequiredLearningEditViewModel
            {
                Id = rule.ItemId,
                Name = values.Name,
                Enabled = values.Enabled,
                TargetKind = values.TargetKind,
                TargetId = values.TargetId,
                AudienceName = values.AudienceName,
                UserNames = values.UserNames,
                DueRule = values.DueRule,
                DueDate = values.DueDate,
                DueDays = values.DueDays,
                ReminderDays = values.ReminderDays,
                EscalateAfterDays = values.EscalateAfterDays,
            };
        }

        await PopulateAsync(model);

        model.Editor = await _editDisplayManager.BuildEditorAsync(model, _updateModelAccessor.ModelUpdater, isNew: string.IsNullOrEmpty(id));

        return View(model);
    }

    /// <summary>
    /// Saves a rule.
    /// </summary>
    [HttpPost]
    [ActionName(nameof(Edit))]
    [Admin("learning/required/edit/{id?}", "RequiredLearningEdit")]
    public async Task<IActionResult> EditPost(RequiredLearningEditViewModel model, string submit)
    {
        if (!await _authorizationService.AuthorizeAsync(User, LearningProgramsPermissions.ManageRequiredLearning))
        {
            return Forbid();
        }

        var rule = string.IsNullOrEmpty(model.Id) ? new LearningRequirement() : await _requiredLearning.FindByIdAsync(model.Id, HttpContext.RequestAborted);

        if (rule is null)
        {
            return NotFound();
        }

        await PopulateAsync(model);

        model.Editor = await _editDisplayManager.UpdateEditorAsync(model, _updateModelAccessor.ModelUpdater, isNew: string.IsNullOrEmpty(model.Id));

        foreach (var error in await _admin.ApplyAsync(rule, new RequiredLearningInput(
            model.Name,
            model.Enabled,
            model.TargetKind,
            model.TargetId,
            model.AudienceName,
            model.UserNames,
            model.DueRule,
            model.DueDate,
            model.DueDays,
            model.ReminderDays,
            model.EscalateAfterDays)))
        {
            ModelState.AddModelError(error.Key, error.Value);
        }

        if (ModelState.IsValid)
        {
            var errors = await _requiredLearning.SaveAsync(rule, HttpContext.RequestAborted);

            foreach (var error in errors)
            {
                ModelState.AddModelError(string.Empty, error);
            }

            if (errors.Count == 0)
            {
                if (submit == "run")
                {
                    var result = await _requiredLearning.RunAsync(rule.ItemId, User.Identity?.Name, HttpContext.RequestAborted);

                    await _notifier.SuccessAsync(H["The rule has been saved and run: it covers {0} people, {1} newly.", result.Covered, result.Added]);

                    return RedirectToAction(nameof(People), new { id = rule.ItemId });
                }

                await _notifier.SuccessAsync(H["The rule has been saved. It runs within the hour, or click Run now."]);

                return RedirectToAction(nameof(Index));
            }
        }

        return View(model);
    }

    /// <summary>
    /// Deletes a rule and the states of its people. Enrollments it made stay.
    /// </summary>
    [HttpPost]
    [Admin("learning/required/delete/{id}", "RequiredLearningDelete")]
    public async Task<IActionResult> Delete(string id)
    {
        if (!await _authorizationService.AuthorizeAsync(User, LearningProgramsPermissions.ManageRequiredLearning))
        {
            return Forbid();
        }

        // The evidence of the rule's exemptions goes with the rule.
        if (!await _admin.DeleteAsync(id, HttpContext.RequestAborted))
        {
            return NotFound();
        }

        await _notifier.SuccessAsync(H["The rule has been deleted. The enrollments it made stay."]);

        return RedirectToAction(nameof(Index));
    }

    /// <summary>
    /// Applies a rule now.
    /// </summary>
    [HttpPost]
    [Admin("learning/required/run/{id}", "RequiredLearningRun")]
    public async Task<IActionResult> Run(string id)
    {
        if (!await _authorizationService.AuthorizeAsync(User, LearningProgramsPermissions.ManageRequiredLearning))
        {
            return Forbid();
        }

        if (await _requiredLearning.FindByIdAsync(id, HttpContext.RequestAborted) is null)
        {
            return NotFound();
        }

        var result = await _requiredLearning.RunAsync(id, User.Identity?.Name, HttpContext.RequestAborted);

        await _notifier.SuccessAsync(H["The rule covers {0} people: {1} newly required, {2} no longer required, {3} states changed.", result.Covered, result.Added, result.Removed, result.Changed]);

        return RedirectToAction(nameof(People), new { id });
    }

    /// <summary>
    /// Lists who a rule covers today, without changing anything.
    /// </summary>
    [HttpGet]
    [Admin("learning/required/preview/{id}", "RequiredLearningPreview")]
    public async Task<IActionResult> Preview(string id)
    {
        if (!await _authorizationService.AuthorizeAsync(User, LearningProgramsPermissions.ManageRequiredLearning))
        {
            return Forbid();
        }

        var rule = await _requiredLearning.FindByIdAsync(id, HttpContext.RequestAborted);

        if (rule is null)
        {
            return NotFound();
        }

        var preview = await _admin.PreviewAsync(rule, 500, HttpContext.RequestAborted);

        return View(new RequiredLearningPreviewViewModel
        {
            Requirement = rule,
            Count = preview.Count,
            List = new AdminListContext<RequiredLearningPreviewRow>
            {
                Source = preview.People
                    .Select(person => new RequiredLearningPreviewRow { UserId = person.UserId, UserName = person.UserName, AlreadyRequired = person.AlreadyRequired })
                    .ToList(),
            },
        });
    }

    /// <summary>
    /// Lists the people under a rule and their state.
    /// </summary>
    [HttpGet]
    [Admin("learning/required/{id}/people", "RequiredLearningPeople")]
    public async Task<IActionResult> People(string id, RequiredLearningState? state, PagerParameters pagerParameters, [FromServices] IOptions<PagerOptions> pagerOptions, [FromServices] IShapeFactory shapeFactory)
    {
        if (!await _authorizationService.AuthorizeAsync(User, LearningProgramsPermissions.ManageRequiredLearning))
        {
            return Forbid();
        }

        var rule = await _requiredLearning.FindByIdAsync(id, HttpContext.RequestAborted);

        if (rule is null)
        {
            return NotFound();
        }

        var pager = new Pager(pagerParameters, pagerOptions.Value);
        var (count, items) = await _requiredLearning.PageAsync(id, state, pager.GetStartIndex(), pager.PageSize, HttpContext.RequestAborted);
        var routeValues = new RouteValueDictionary { { "id", id } };

        if (state is not null)
        {
            routeValues["state"] = state.ToString();
        }

        return View(new RequiredLearningPeopleViewModel
        {
            Requirement = rule,
            TargetName = await _admin.GetTargetNameAsync(rule, HttpContext.RequestAborted),
            State = state,
            CanExempt = await _authorizationService.AuthorizeAsync(User, LearningProgramsPermissions.ExemptFromRequiredLearning),
            LastRun = await ProgramsDatesFormat(rule.LastRunUtc),
            List = new AdminListContext<RequiredLearningAssignment>
            {
                Source = items.ToList(),
                Pager = await shapeFactory.PagerAsync(pager, count, routeValues),
            },
        });
    }

    /// <summary>
    /// Shows the form that exempts a person.
    /// </summary>
    [HttpGet]
    [Admin("learning/required/exempt/{id}", "RequiredLearningExempt")]
    public async Task<IActionResult> Exempt(string id)
    {
        if (!await _authorizationService.AuthorizeAsync(User, LearningProgramsPermissions.ExemptFromRequiredLearning))
        {
            return Forbid();
        }

        var assignment = await _requiredLearning.FindAssignmentAsync(id, HttpContext.RequestAborted);

        if (assignment is null)
        {
            return NotFound();
        }

        var model = await ExemptModelAsync(assignment, new RequiredLearningExemptViewModel { AssignmentId = id });

        model.Editor = await _exemptDisplayManager.BuildEditorAsync(model, _updateModelAccessor.ModelUpdater, isNew: true);

        return View(model);
    }

    /// <summary>
    /// Exempts a person, with a reason and an optional evidence file kept as a protected file.
    /// </summary>
    [HttpPost]
    [ActionName(nameof(Exempt))]
    [Admin("learning/required/exempt/{id}", "RequiredLearningExempt")]
    public async Task<IActionResult> ExemptPost(string id, RequiredLearningExemptViewModel model, IFormFile evidence)
    {
        if (!await _authorizationService.AuthorizeAsync(User, LearningProgramsPermissions.ExemptFromRequiredLearning))
        {
            return Forbid();
        }

        var assignment = await _requiredLearning.FindAssignmentAsync(id, HttpContext.RequestAborted);

        if (assignment is null)
        {
            return NotFound();
        }

        await ExemptModelAsync(assignment, model);

        model.Editor = await _exemptDisplayManager.UpdateEditorAsync(model, _updateModelAccessor.ModelUpdater, isNew: true);

        if (string.IsNullOrWhiteSpace(model.Reason))
        {
            ModelState.AddModelError(nameof(model.Reason), S["Say why the person is exempt."]);
        }

        if (evidence is { Length: > MaxEvidenceBytes })
        {
            ModelState.AddModelError(string.Empty, S["The evidence file is larger than 10 MB."]);
        }

        if (!ModelState.IsValid)
        {
            return View(model);
        }

        RequiredLearningExemptResult result;

        if (evidence is { Length: > 0 })
        {
            await using var stream = evidence.OpenReadStream();

            result = await _admin.ExemptAsync(id, model.Reason, User.Identity?.Name, evidence.FileName, stream, HttpContext.RequestAborted);
        }
        else
        {
            result = await _admin.ExemptAsync(id, model.Reason, User.Identity?.Name, cancellationToken: HttpContext.RequestAborted);
        }

        if (result.Succeeded)
        {
            await _notifier.SuccessAsync(H["The person is exempt."]);
        }
        else
        {
            await _notifier.ErrorAsync(H["A completed or no longer required person can't be exempted."]);
        }

        return RedirectToAction(nameof(People), new { id = assignment.RequirementId });
    }

    /// <summary>
    /// Takes an exemption back.
    /// </summary>
    [HttpPost]
    [Admin("learning/required/unexempt/{id}", "RequiredLearningRemoveExemption")]
    public async Task<IActionResult> RemoveExemption(string id)
    {
        if (!await _authorizationService.AuthorizeAsync(User, LearningProgramsPermissions.ExemptFromRequiredLearning))
        {
            return Forbid();
        }

        // The evidence of an exemption taken back is not kept.
        var assignment = await _admin.RemoveExemptionAsync(id, User.Identity?.Name, HttpContext.RequestAborted);

        if (assignment is null)
        {
            return NotFound();
        }

        await _notifier.SuccessAsync(H["The exemption has been taken back."]);

        return RedirectToAction(nameof(People), new { id = assignment.RequirementId });
    }

    /// <summary>
    /// Opens the evidence of an exemption.
    /// </summary>
    [HttpGet]
    [Admin("learning/required/evidence/{id}", "RequiredLearningEvidence")]
    public async Task<IActionResult> Evidence(string id, [FromServices] IProtectedFileLinks<RequiredLearningEvidence> links)
    {
        var assignment = await _requiredLearning.FindAssignmentAsync(id, HttpContext.RequestAborted);

        if (assignment?.Exemption?.EvidenceFileId is not { } fileId)
        {
            return NotFound();
        }

        // Opened through the area's links, so the store's own rule is the only path: every policy must allow it, and
        // an area with no policy serves nothing.
        var opened = await links.OpenAsync(links.CreateToken(fileId, assignment.ItemId, TimeSpan.FromMinutes(1)), User, HttpContext.RequestAborted);

        if (opened is not { } found)
        {
            return Forbid();
        }

        return File(found.Content, "application/octet-stream", found.File.FileName);
    }

    private async Task<RequiredLearningExemptViewModel> ExemptModelAsync(RequiredLearningAssignment assignment, RequiredLearningExemptViewModel model)
    {
        var rule = await _requiredLearning.FindByIdAsync(assignment.RequirementId, HttpContext.RequestAborted);

        model.AssignmentId = assignment.ItemId;
        model.RequirementId = assignment.RequirementId;
        model.RequirementName = rule?.Name;
        model.UserName = (await _users.GetUserNamesAsync([assignment.UserId])).TryGetValue(assignment.UserId, out var name) ? name : assignment.UserId;

        return model;
    }

    private Task<string> ProgramsDatesFormat(DateTime? utc)
        => Drivers.ProgramsDates.FormatAsync(_localClock, utc, withTime: true);

    private async Task PopulateAsync(RequiredLearningEditViewModel model)
    {
        var targets = new List<RequiredLearningTargetChoice>();

        foreach (var target in _targets)
        {
            targets.Add(new RequiredLearningTargetChoice
            {
                Kind = target.Kind,
                DisplayName = target.DisplayName,
                Options = (await target.GetOptionsAsync(HttpContext.RequestAborted))
                    .Select(option => new SelectListItem(option.DisplayText, option.Id, target.Kind == model.TargetKind && option.Id == model.TargetId))
                    .ToList(),
            });
        }

        model.Targets = targets;
        model.Audiences = (await _audiences.ListAsync(HttpContext.RequestAborted))
            .Select(audience => new SelectListItem(audience.DisplayName, audience.Name, string.Equals(audience.Name, model.AudienceName, StringComparison.OrdinalIgnoreCase)))
            .ToList();
    }
}
