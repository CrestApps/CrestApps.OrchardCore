using CrestApps.Core.Services;
using CrestApps.OrchardCore.Core.Controllers;
using CrestApps.OrchardCore.Learning.Surveys.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Localization;
using Microsoft.Extensions.Localization;
using OrchardCore.Admin;
using OrchardCore.DisplayManagement;
using OrchardCore.DisplayManagement.ModelBinding;
using OrchardCore.DisplayManagement.Notify;
using OrchardCore.Modules;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Learning.Surveys.Controllers;

/// <summary>
/// Manages the rules that ask learners and their managers about a completed course.
/// </summary>
[Admin]
[Feature(LearningSurveysConstants.EvaluationsFeature)]
public sealed class EvaluationRulesController : CatalogAdminController<EvaluationRule>
{
    /// <summary>
    /// Initializes a new instance of the <see cref="EvaluationRulesController"/> class.
    /// </summary>
    /// <param name="manager">The evaluation rules.</param>
    /// <param name="authorizationService">The authorization service.</param>
    /// <param name="updateModelAccessor">The update model accessor.</param>
    /// <param name="displayManager">The display manager.</param>
    /// <param name="notifier">The notifier.</param>
    /// <param name="htmlLocalizer">The HTML localizer.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public EvaluationRulesController(
        ICatalogManager<EvaluationRule> manager,
        IAuthorizationService authorizationService,
        IUpdateModelAccessor updateModelAccessor,
        IDisplayManager<EvaluationRule> displayManager,
        INotifier notifier,
        IHtmlLocalizer<EvaluationRulesController> htmlLocalizer,
        IStringLocalizer<EvaluationRulesController> stringLocalizer)
        : base(manager, authorizationService, updateModelAccessor, displayManager, notifier, htmlLocalizer, stringLocalizer)
    {
    }

    /// <inheritdoc/>
    protected override Permission ManagePermission
        => LearningSurveysPermissions.ManageTrainingEvaluations;

    /// <inheritdoc/>
    protected override LocalizedString CreateDisplayName
        => S["Evaluation rule"];

    /// <inheritdoc/>
    protected override LocalizedString NewDisplayName
        => S["New evaluation rule"];

    /// <inheritdoc/>
    protected override LocalizedHtmlString CreatedNotification
        => H["A new evaluation rule has been created successfully."];

    /// <inheritdoc/>
    protected override LocalizedHtmlString UpdatedNotification
        => H["The evaluation rule has been updated successfully."];

    /// <inheritdoc/>
    protected override LocalizedHtmlString DeletedNotification
        => H["The evaluation rule has been deleted successfully."];

    /// <inheritdoc/>
    protected override IEnumerable<EvaluationRule> OrderAll(IEnumerable<EvaluationRule> entries)
        => entries.OrderBy(entry => entry.DisplayText, StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Lists the evaluation rules by name.
    /// </summary>
    /// <returns>The list view.</returns>
    [HttpGet]
    [Admin("learning/evaluations", "LearningEvaluationRulesIndex")]
    public Task<IActionResult> Index()
        => IndexAllAsync();

    /// <summary>
    /// Shows the editor for a new evaluation rule.
    /// </summary>
    /// <returns>The create view.</returns>
    [HttpGet]
    [Admin("learning/evaluations/create", "LearningEvaluationRulesCreate")]
    public Task<IActionResult> Create()
        => CreateAsync();

    /// <summary>
    /// Saves a new evaluation rule.
    /// </summary>
    /// <returns>A redirect to the list, or the form when it is not valid.</returns>
    [HttpPost]
    [ActionName(nameof(Create))]
    [Admin("learning/evaluations/create", "LearningEvaluationRulesCreate")]
    public Task<IActionResult> CreatePost()
        => CreatePostAsync();

    /// <summary>
    /// Shows the editor of an evaluation rule.
    /// </summary>
    /// <param name="id">The rule's identifier.</param>
    /// <returns>The edit view.</returns>
    [HttpGet]
    [Admin("learning/evaluations/edit/{id}", "LearningEvaluationRulesEdit")]
    public Task<IActionResult> Edit(string id)
        => EditAsync(id);

    /// <summary>
    /// Saves an evaluation rule.
    /// </summary>
    /// <param name="id">The rule's identifier.</param>
    /// <returns>A redirect to the list, or the form when it is not valid.</returns>
    [HttpPost]
    [ActionName(nameof(Edit))]
    [Admin("learning/evaluations/edit/{id}", "LearningEvaluationRulesEdit")]
    public Task<IActionResult> EditPost(string id)
        => EditPostAsync(id);

    /// <summary>
    /// Deletes an evaluation rule.
    /// </summary>
    /// <param name="id">The rule's identifier.</param>
    /// <returns>A redirect to the list.</returns>
    [HttpPost]
    [Admin("learning/evaluations/delete/{id}", "LearningEvaluationRulesDelete")]
    public Task<IActionResult> Delete(string id)
        => DeleteAsync(id);
}
