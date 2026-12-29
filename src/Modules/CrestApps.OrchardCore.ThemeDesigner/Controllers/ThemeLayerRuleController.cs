using CrestApps.OrchardCore.ThemeDesigner.Services;
using CrestApps.OrchardCore.ThemeDesigner.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Localization;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Admin;
using OrchardCore.DisplayManagement;
using OrchardCore.DisplayManagement.ModelBinding;
using OrchardCore.DisplayManagement.Notify;
using OrchardCore.Modules;
using OrchardCore.Rules;
using OrchardCore.Rules.Services;
using LayersPermissions = OrchardCore.Layers.Permissions;

namespace CrestApps.OrchardCore.ThemeDesigner.Controllers;

/// <summary>
/// Changes the conditions of a layer. Orchard Core's rule editor shows them and calls these actions, whose names it expects.
/// Every change is saved at once, and applies at once to all the widgets in the layer.
/// </summary>
[Feature(ThemeDesignerConstants.Features.Layers)]
[Admin("design/layers/conditions/{action}", "ThemeLayerRule.{action}")]
public sealed class ThemeLayerRuleController : Controller
{
    private readonly IAuthorizationService _authorizationService;
    private readonly IServiceProvider _serviceProvider;
    private readonly IDisplayManager<Condition> _conditionDisplayManager;
    private readonly IEnumerable<IConditionFactory> _conditionFactories;
    private readonly IUpdateModelAccessor _updateModelAccessor;
    private readonly INotifier _notifier;

    internal readonly IHtmlLocalizer H;

    public ThemeLayerRuleController(
        IAuthorizationService authorizationService,
        IServiceProvider serviceProvider,
        IDisplayManager<Condition> conditionDisplayManager,
        IEnumerable<IConditionFactory> conditionFactories,
        IUpdateModelAccessor updateModelAccessor,
        INotifier notifier,
        IHtmlLocalizer<ThemeLayerRuleController> htmlLocalizer)
    {
        _authorizationService = authorizationService;
        _serviceProvider = serviceProvider;
        _conditionDisplayManager = conditionDisplayManager;
        _conditionFactories = conditionFactories;
        _updateModelAccessor = updateModelAccessor;
        _notifier = notifier;
        H = htmlLocalizer;
    }

    public async Task<IActionResult> Create(string layer, string type, string conditionGroupId, string returnUrl)
    {
        if (!await CanManageAsync())
        {
            return Forbid();
        }

        if ((await Layers.FindAsync(layer))?.Rule?.FindConditionGroup(conditionGroupId) is null || CreateCondition(type) is not { } condition)
        {
            return NotFound();
        }

        return View(CreateModel(layer, await _conditionDisplayManager.BuildEditorAsync(condition, _updateModelAccessor.ModelUpdater, isNew: true, string.Empty, string.Empty), returnUrl));
    }

    [HttpPost]
    [ActionName(nameof(Create))]
    public async Task<IActionResult> CreatePost([FromQuery] string layer, [FromQuery] string type, [FromQuery] string conditionGroupId, [FromQuery] string returnUrl)
    {
        if (!await CanManageAsync())
        {
            return Forbid();
        }

        if (CreateCondition(type) is not { } condition)
        {
            return NotFound();
        }

        var editor = await _conditionDisplayManager.UpdateEditorAsync(condition, _updateModelAccessor.ModelUpdater, isNew: true, string.Empty, string.Empty);

        if (!ModelState.IsValid)
        {
            return View(CreateModel(layer, editor, returnUrl));
        }

        var result = await Layers.ChangeAsync(layer, changed =>
        {
            var group = changed.LayerRule.FindConditionGroup(conditionGroupId);

            group?.Conditions.Add(condition);

            return group is not null;
        });

        return await ShowLayerAsync(result, H["The condition is added."], layer, returnUrl);
    }

    public async Task<IActionResult> Edit(string layer, string conditionId, string returnUrl)
    {
        if (!await CanManageAsync())
        {
            return Forbid();
        }

        if ((await Layers.FindAsync(layer))?.Rule?.FindCondition(conditionId) is not { } condition || condition is Rule)
        {
            return NotFound();
        }

        return View(CreateModel(layer, await _conditionDisplayManager.BuildEditorAsync(condition, _updateModelAccessor.ModelUpdater, isNew: false, string.Empty, string.Empty), returnUrl));
    }

    [HttpPost]
    [ActionName(nameof(Edit))]
    public async Task<IActionResult> EditPost([FromQuery] string layer, [FromQuery] string conditionId, [FromQuery] string returnUrl)
    {
        if (!await CanManageAsync())
        {
            return Forbid();
        }

        IShape editor = null;
        var result = await Layers.ChangeAsync(layer, async changed =>
        {
            if (changed.LayerRule.FindCondition(conditionId) is not { } condition || condition is Rule)
            {
                return false;
            }

            editor = await _conditionDisplayManager.UpdateEditorAsync(condition, _updateModelAccessor.ModelUpdater, isNew: false, string.Empty, string.Empty);

            return ModelState.IsValid;
        });

        return editor is not null && !ModelState.IsValid
            ? View(CreateModel(layer, editor, returnUrl))
            : await ShowLayerAsync(result, H["The condition is saved."], layer, returnUrl);
    }

    // The confirmation dialog posts the values of the link's address as a form.
    [HttpPost]
    public async Task<IActionResult> Delete(string layer, string conditionId, string returnUrl)
    {
        if (!await CanManageAsync())
        {
            return Forbid();
        }

        return await ShowLayerAsync(
            await Layers.ChangeAsync(layer, changed => changed.LayerRule.RemoveCondition(conditionId)),
            H["The condition is deleted."],
            layer,
            returnUrl);
    }

    /// <summary>
    /// Moves a condition. The script of the rule editor calls it after one is dragged.
    /// </summary>
    [HttpPost]
    public async Task<IActionResult> UpdateOrder([FromQuery] string layer, string conditionId, string toConditionId, int toPosition)
    {
        if (!await CanManageAsync())
        {
            return Forbid();
        }

        return await Layers.ChangeAsync(layer, changed => changed.LayerRule.MoveCondition(conditionId, toConditionId, toPosition)) switch
        {
            null => NotFound(),
            { Succeeded: true } => Ok(),
            _ => Conflict(),
        };
    }

    // The type is internal, which the constructor of a public controller can't take.
    private ThemeLayers Layers
        => _serviceProvider.GetRequiredService<ThemeLayers>();

    private Task<bool> CanManageAsync()
        => _authorizationService.AuthorizeAsync(User, LayersPermissions.ManageLayers);

    private Condition CreateCondition(string type)
        => _conditionFactories.FirstOrDefault(factory => factory.Name == type)?.Create();

    private async Task<IActionResult> ShowLayerAsync(ThemeDesignResult result, LocalizedHtmlString success, string layer, string returnUrl)
    {
        if (result is null)
        {
            return NotFound();
        }

        await _notifier.NotifyAsync(result, success);

        return RedirectToAction(nameof(ThemeLayersController.Edit), "ThemeLayers", new { layer, returnUrl });
    }

    private static ThemeLayerConditionViewModel CreateModel(string layer, IShape editor, string returnUrl)
        => new()
        {
            Layer = layer,
            Editor = editor,
            ReturnUrl = returnUrl,
        };
}
