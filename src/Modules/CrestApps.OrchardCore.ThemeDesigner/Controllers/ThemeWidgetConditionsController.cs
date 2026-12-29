using CrestApps.OrchardCore.ThemeDesigner.Models;
using CrestApps.OrchardCore.ThemeDesigner.Services;
using CrestApps.OrchardCore.ThemeDesigner.ViewModels;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Localization;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore;
using OrchardCore.Admin;
using OrchardCore.DisplayManagement;
using OrchardCore.DisplayManagement.ModelBinding;
using OrchardCore.DisplayManagement.Notify;
using OrchardCore.Rules;
using OrchardCore.Rules.Services;

namespace CrestApps.OrchardCore.ThemeDesigner.Controllers;

/// <summary>
/// When a widget of a profile shows, edited with the conditions and editors of Orchard Core's Rules, as Layers does. Every
/// change is saved in the profile and kept in the widget's history.
/// </summary>
[Admin("appearance-customizations/{profileId:length(26)}/when-it-shows/{itemId}/{action}", "ThemeWidgetConditions.{action}")]
public sealed class ThemeWidgetConditionsController : Controller
{
    private readonly IThemeProfileManager _profileManager;
    private readonly IThemeProfileItemManager _itemManager;
    private readonly IServiceProvider _serviceProvider;
    private readonly IDisplayManager<Condition> _conditionDisplayManager;
    private readonly IDisplayManager<Rule> _ruleDisplayManager;
    private readonly IEnumerable<IConditionFactory> _conditionFactories;
    private readonly IConditionIdGenerator _conditionIdGenerator;
    private readonly IUpdateModelAccessor _updateModelAccessor;
    private readonly INotifier _notifier;

    internal readonly IHtmlLocalizer H;

    public ThemeWidgetConditionsController(
        IThemeProfileManager profileManager,
        IThemeProfileItemManager itemManager,
        IServiceProvider serviceProvider,
        IDisplayManager<Condition> conditionDisplayManager,
        IDisplayManager<Rule> ruleDisplayManager,
        IEnumerable<IConditionFactory> conditionFactories,
        IConditionIdGenerator conditionIdGenerator,
        IUpdateModelAccessor updateModelAccessor,
        INotifier notifier,
        IHtmlLocalizer<ThemeWidgetConditionsController> htmlLocalizer)
    {
        _profileManager = profileManager;
        _itemManager = itemManager;
        _serviceProvider = serviceProvider;
        _conditionDisplayManager = conditionDisplayManager;
        _ruleDisplayManager = ruleDisplayManager;
        _conditionFactories = conditionFactories;
        _conditionIdGenerator = conditionIdGenerator;
        _updateModelAccessor = updateModelAccessor;
        _notifier = notifier;
        H = htmlLocalizer;
    }

    [Admin("appearance-customizations/{profileId:length(26)}/when-it-shows/{itemId}", "ThemeWidgetConditions")]
    public async Task<IActionResult> Index(string profileId, string itemId)
    {
        if (!await _itemManager.CanManageAsync(ThemeProfileItemKinds.Widget))
        {
            return Forbid();
        }

        if (await FindAsync(profileId, itemId) is not { } found)
        {
            return NotFound();
        }

        var rule = found.Widget.Rule;
        var model = CreateModel(found);

        model.RuleId = rule.ConditionId;

        if (rule.Conditions.Count > 0)
        {
            model.Rule = await _ruleDisplayManager.BuildDisplayAsync(rule, _updateModelAccessor.ModelUpdater, OrchardCoreConstants.DisplayType.Summary);
            model.Rule.Properties["ConditionId"] = rule.ConditionId;
        }

        // The dialog of the Rules module, whose script adds the group to the address.
        foreach (var factory in _conditionFactories)
        {
            var condition = factory.Create();
            dynamic thumbnail = await _conditionDisplayManager.BuildDisplayAsync(condition, _updateModelAccessor.ModelUpdater, OrchardCoreConstants.DisplayType.Thumbnail);

            thumbnail.Condition = condition;
            thumbnail.TargetUrl = Url.Action(nameof(Create), new { profileId, itemId, type = factory.Name });
            model.Thumbnails.Add(factory.Name, thumbnail);
        }

        return View(model);
    }

    public async Task<IActionResult> Create(string profileId, string itemId, string type, string conditionGroupId)
    {
        if (!await _itemManager.CanManageAsync(ThemeProfileItemKinds.Widget))
        {
            return Forbid();
        }

        if (await FindAsync(profileId, itemId) is not { } found ||
            FindGroup(found.Widget.Rule, conditionGroupId) is null ||
            CreateCondition(type) is not { } condition)
        {
            return NotFound();
        }

        var model = CreateModel(found);

        model.Editor = await _conditionDisplayManager.BuildEditorAsync(condition, _updateModelAccessor.ModelUpdater, isNew: true, string.Empty, string.Empty);

        return View(model);
    }

    [HttpPost]
    [ActionName(nameof(Create))]
    public async Task<IActionResult> CreatePost(string profileId, string itemId, [FromQuery] string type, [FromQuery] string conditionGroupId)
    {
        if (!await _itemManager.CanManageAsync(ThemeProfileItemKinds.Widget))
        {
            return Forbid();
        }

        if (await FindAsync(profileId, itemId) is not { } found ||
            FindGroup(found.Widget.Rule, conditionGroupId) is not { } group ||
            CreateCondition(type) is not { } condition)
        {
            return NotFound();
        }

        var editor = await _conditionDisplayManager.UpdateEditorAsync(condition, _updateModelAccessor.ModelUpdater, isNew: true, string.Empty, string.Empty);

        if (!ModelState.IsValid)
        {
            var model = CreateModel(found);
            model.Editor = editor;

            return View(model);
        }

        _conditionIdGenerator.GenerateUniqueId(condition);
        group.Conditions.Add(condition);

        return await SaveAsync(profileId, found, H["The condition is added. Visitors see the change when you publish the profile."]);
    }

    public async Task<IActionResult> Edit(string profileId, string itemId, string conditionId)
    {
        if (!await _itemManager.CanManageAsync(ThemeProfileItemKinds.Widget))
        {
            return Forbid();
        }

        if (await FindAsync(profileId, itemId) is not { } found || Find(found.Widget.Rule, conditionId).Condition is not { } condition)
        {
            return NotFound();
        }

        var model = CreateModel(found);

        model.Editor = await _conditionDisplayManager.BuildEditorAsync(condition, _updateModelAccessor.ModelUpdater, isNew: false, string.Empty, string.Empty);

        return View(model);
    }

    [HttpPost]
    [ActionName(nameof(Edit))]
    public async Task<IActionResult> EditPost(string profileId, string itemId, [FromQuery] string conditionId)
    {
        if (!await _itemManager.CanManageAsync(ThemeProfileItemKinds.Widget))
        {
            return Forbid();
        }

        if (await FindAsync(profileId, itemId) is not { } found || Find(found.Widget.Rule, conditionId).Condition is not { } condition)
        {
            return NotFound();
        }

        var editor = await _conditionDisplayManager.UpdateEditorAsync(condition, _updateModelAccessor.ModelUpdater, isNew: false, string.Empty, string.Empty);

        if (!ModelState.IsValid)
        {
            var model = CreateModel(found);
            model.Editor = editor;

            return View(model);
        }

        return await SaveAsync(profileId, found, H["The condition is saved. Visitors see the change when you publish the profile."]);
    }

    [HttpPost]
    public async Task<IActionResult> Delete(string profileId, string itemId, string conditionId)
    {
        if (!await _itemManager.CanManageAsync(ThemeProfileItemKinds.Widget))
        {
            return Forbid();
        }

        if (await FindAsync(profileId, itemId) is not { } found || Find(found.Widget.Rule, conditionId) is not { Condition: { } condition, Parent: { } parent })
        {
            return NotFound();
        }

        parent.Conditions.Remove(condition);

        return await SaveAsync(profileId, found, found.Widget.Rule.Conditions.Count == 0
            ? H["The last condition is deleted, so the widget shows on every page once you publish the profile."]
            : H["The condition is deleted. Visitors see the change when you publish the profile."]);
    }

    /// <summary>
    /// Moves a condition. The script of the Rules module calls it after one is dragged.
    /// </summary>
    [HttpPost]
    public async Task<IActionResult> Move(string profileId, string itemId, string conditionId, string toConditionId, int toPosition)
    {
        if (!await _itemManager.CanManageAsync(ThemeProfileItemKinds.Widget))
        {
            return Forbid();
        }

        if (await FindAsync(profileId, itemId) is not { } found ||
            Find(found.Widget.Rule, conditionId) is not { Condition: { } condition, Parent: { } parent } ||
            FindGroup(found.Widget.Rule, toConditionId) is not { } target ||
            Contains(condition, target))
        {
            return NotFound();
        }

        parent.Conditions.Remove(condition);
        target.Conditions.Insert(Math.Clamp(toPosition, 0, target.Conditions.Count), condition);

        return (await StoreAsync(profileId, found)).Succeeded ? Ok() : Conflict();
    }

    private async Task<FoundWidget> FindAsync(string profileId, string itemId)
    {
        if (await _profileManager.GetSummaryAsync(profileId) is not { } profile ||
            await _itemManager.GetAsync(profileId, itemId) is not { Hidden: false } item ||
            Widgets.Read(item) is not { } widget)
        {
            return null;
        }

        widget.Rule ??= new Rule();

        return new FoundWidget(profile, item, widget);
    }

    // The type is internal, which the constructor of a public controller can't take.
    private ThemeWidgets Widgets
        => _serviceProvider.GetRequiredService<ThemeWidgets>();

    private Task<ThemeDesignResult> StoreAsync(string profileId, FoundWidget found)
    {
        Widgets.Write(found.Item, found.Widget);

        return _itemManager.SaveAsync(profileId, found.Item, found.Item.Revision);
    }

    private async Task<IActionResult> SaveAsync(string profileId, FoundWidget found, LocalizedHtmlString success)
    {
        await _notifier.NotifyAsync(await StoreAsync(profileId, found), success);

        return RedirectToAction(nameof(Index), new { profileId, itemId = found.Item.ItemId });
    }

    private Condition CreateCondition(string type)
        => _conditionFactories.FirstOrDefault(factory => factory.Name == type)?.Create();

    private static ThemeWidgetConditionsViewModel CreateModel(FoundWidget found)
        => new()
        {
            Profile = found.Profile,
            Item = found.Item,
        };

    private static ConditionGroup FindGroup(Rule rule, string conditionId)
        => string.Equals(rule.ConditionId, conditionId, StringComparison.OrdinalIgnoreCase)
            ? rule
            : Find(rule, conditionId).Condition as ConditionGroup;

    private static (Condition Condition, ConditionGroup Parent) Find(ConditionGroup group, string conditionId)
    {
        foreach (var condition in group.Conditions)
        {
            if (string.Equals(condition.ConditionId, conditionId, StringComparison.OrdinalIgnoreCase))
            {
                return (condition, group);
            }

            if (condition is ConditionGroup nested && Find(nested, conditionId) is { Condition: not null } found)
            {
                return found;
            }
        }

        return default;
    }

    // A group can't be moved into itself.
    private static bool Contains(Condition condition, ConditionGroup target)
        => condition == target || (condition is ConditionGroup group && group.Conditions.Exists(nested => Contains(nested, target)));

    private sealed record FoundWidget(ThemeProfileSummary Profile, ThemeProfileItem Item, ThemeWidget Widget);
}
