using CrestApps.OrchardCore.ThemeDesigner.Models;
using CrestApps.OrchardCore.ThemeDesigner.Services;
using CrestApps.OrchardCore.ThemeDesigner.ViewModels;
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

namespace CrestApps.OrchardCore.ThemeDesigner.Controllers;

/// <summary>
/// Keeps the conditions of a layer in its profile. Orchard Core's rule editor shows them and calls these actions, whose
/// names it expects. Every change is saved at once and kept in the layer's history.
/// </summary>
[Feature(ThemeDesignerConstants.Features.Layers)]
[Admin("appearance-customizations/{profileId:length(26)}/layers/{itemId}/conditions/{action}", "ThemeLayerRule.{action}")]
public sealed class ThemeLayerRuleController : Controller
{
    private readonly IThemeProfileManager _profileManager;
    private readonly IThemeProfileItemManager _itemManager;
    private readonly IServiceProvider _serviceProvider;
    private readonly IDisplayManager<Condition> _conditionDisplayManager;
    private readonly IEnumerable<IConditionFactory> _conditionFactories;
    private readonly IUpdateModelAccessor _updateModelAccessor;
    private readonly INotifier _notifier;

    internal readonly IHtmlLocalizer H;

    public ThemeLayerRuleController(
        IThemeProfileManager profileManager,
        IThemeProfileItemManager itemManager,
        IServiceProvider serviceProvider,
        IDisplayManager<Condition> conditionDisplayManager,
        IEnumerable<IConditionFactory> conditionFactories,
        IUpdateModelAccessor updateModelAccessor,
        INotifier notifier,
        IHtmlLocalizer<ThemeLayerRuleController> htmlLocalizer)
    {
        _profileManager = profileManager;
        _itemManager = itemManager;
        _serviceProvider = serviceProvider;
        _conditionDisplayManager = conditionDisplayManager;
        _conditionFactories = conditionFactories;
        _updateModelAccessor = updateModelAccessor;
        _notifier = notifier;
        H = htmlLocalizer;
    }

    public async Task<IActionResult> Create(string profileId, string itemId, string type, string conditionGroupId, string returnUrl)
    {
        if (!await _itemManager.CanManageAsync(ThemeProfileItemKinds.Layer))
        {
            return Forbid();
        }

        if (await FindAsync(profileId, itemId) is not { } found ||
            found.Layer.LayerRule.FindConditionGroup(conditionGroupId) is null ||
            CreateCondition(type) is not { } condition)
        {
            return NotFound();
        }

        return View(CreateModel(found, await _conditionDisplayManager.BuildEditorAsync(condition, _updateModelAccessor.ModelUpdater, isNew: true, string.Empty, string.Empty), returnUrl));
    }

    [HttpPost]
    [ActionName(nameof(Create))]
    public async Task<IActionResult> CreatePost(string profileId, string itemId, [FromQuery] string type, [FromQuery] string conditionGroupId, [FromQuery] string returnUrl)
    {
        if (!await _itemManager.CanManageAsync(ThemeProfileItemKinds.Layer))
        {
            return Forbid();
        }

        if (await FindAsync(profileId, itemId) is not { } found ||
            found.Layer.LayerRule.FindConditionGroup(conditionGroupId) is not { } group ||
            CreateCondition(type) is not { } condition)
        {
            return NotFound();
        }

        var editor = await _conditionDisplayManager.UpdateEditorAsync(condition, _updateModelAccessor.ModelUpdater, isNew: true, string.Empty, string.Empty);

        if (!ModelState.IsValid)
        {
            return View(CreateModel(found, editor, returnUrl));
        }

        group.Conditions.Add(condition);

        return await SaveAsync(profileId, found, H["The condition is added. Visitors see the change when you publish the profile."], returnUrl);
    }

    public async Task<IActionResult> Edit(string profileId, string itemId, string conditionId, string returnUrl)
    {
        if (!await _itemManager.CanManageAsync(ThemeProfileItemKinds.Layer))
        {
            return Forbid();
        }

        if (await FindAsync(profileId, itemId) is not { } found || found.Layer.LayerRule.FindCondition(conditionId) is not { } condition || condition is Rule)
        {
            return NotFound();
        }

        return View(CreateModel(found, await _conditionDisplayManager.BuildEditorAsync(condition, _updateModelAccessor.ModelUpdater, isNew: false, string.Empty, string.Empty), returnUrl));
    }

    [HttpPost]
    [ActionName(nameof(Edit))]
    public async Task<IActionResult> EditPost(string profileId, string itemId, [FromQuery] string conditionId, [FromQuery] string returnUrl)
    {
        if (!await _itemManager.CanManageAsync(ThemeProfileItemKinds.Layer))
        {
            return Forbid();
        }

        if (await FindAsync(profileId, itemId) is not { } found || found.Layer.LayerRule.FindCondition(conditionId) is not { } condition || condition is Rule)
        {
            return NotFound();
        }

        var editor = await _conditionDisplayManager.UpdateEditorAsync(condition, _updateModelAccessor.ModelUpdater, isNew: false, string.Empty, string.Empty);

        return ModelState.IsValid
            ? await SaveAsync(profileId, found, H["The condition is saved. Visitors see the change when you publish the profile."], returnUrl)
            : View(CreateModel(found, editor, returnUrl));
    }

    [HttpPost]
    public async Task<IActionResult> Delete(string profileId, string itemId, string conditionId, string returnUrl)
    {
        if (!await _itemManager.CanManageAsync(ThemeProfileItemKinds.Layer))
        {
            return Forbid();
        }

        if (await FindAsync(profileId, itemId) is not { } found || !found.Layer.LayerRule.RemoveCondition(conditionId))
        {
            return NotFound();
        }

        return await SaveAsync(profileId, found, H["The condition is deleted. Visitors see the change when you publish the profile."], returnUrl);
    }

    /// <summary>
    /// Moves a condition. The script of the rule editor calls it after one is dragged.
    /// </summary>
    [HttpPost]
    public async Task<IActionResult> UpdateOrder(string profileId, string itemId, string conditionId, string toConditionId, int toPosition)
    {
        if (!await _itemManager.CanManageAsync(ThemeProfileItemKinds.Layer))
        {
            return Forbid();
        }

        if (await FindAsync(profileId, itemId) is not { } found || !found.Layer.LayerRule.MoveCondition(conditionId, toConditionId, toPosition))
        {
            return NotFound();
        }

        return (await StoreAsync(profileId, found)).Succeeded ? Ok() : Conflict();
    }

    // The type is internal, which the constructor of a public controller can't take.
    private ThemeLayers Layers
        => _serviceProvider.GetRequiredService<ThemeLayers>();

    private async Task<FoundLayer> FindAsync(string profileId, string itemId)
        => await _profileManager.GetSummaryAsync(profileId) is { } profile &&
            await _itemManager.GetAsync(profileId, itemId) is { Hidden: false } item &&
            Layers.Read(item) is { } layer
                ? new FoundLayer(profile, item, layer)
                : null;

    private Condition CreateCondition(string type)
        => _conditionFactories.FirstOrDefault(factory => factory.Name == type)?.Create();

    private Task<ThemeDesignResult> StoreAsync(string profileId, FoundLayer found)
    {
        Layers.Write(found.Item, found.Layer);

        return _itemManager.SaveAsync(profileId, found.Item, found.Item.Revision);
    }

    private async Task<IActionResult> SaveAsync(string profileId, FoundLayer found, LocalizedHtmlString success, string returnUrl)
    {
        await _notifier.NotifyAsync(await StoreAsync(profileId, found), success);

        return RedirectToAction(nameof(ThemeProfileItemsController.Edit), "ThemeProfileItems", new { profileId, itemId = found.Item.ItemId, returnUrl });
    }

    private static ThemeLayerConditionViewModel CreateModel(FoundLayer found, IShape editor, string returnUrl)
        => new()
        {
            Profile = found.Profile,
            Item = found.Item,
            Editor = editor,
            ReturnUrl = returnUrl,
        };

    private sealed record FoundLayer(ThemeProfileSummary Profile, ThemeProfileItem Item, ThemeLayer Layer);
}
