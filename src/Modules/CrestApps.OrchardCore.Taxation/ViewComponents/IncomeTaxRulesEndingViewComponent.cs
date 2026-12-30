using CrestApps.OrchardCore.Taxation.Core;
using CrestApps.OrchardCore.Taxation.Services;
using CrestApps.OrchardCore.Taxation.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using OrchardCore.Environment.Shell;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Taxation.ViewComponents;

/// <summary>
/// The banner that says which income tax rules end soon, and which shipped recipe has the next ones. Other modules
/// invoke it by name (<c>IncomeTaxRulesEnding</c>) on the pages where their people prepare payments. It renders nothing
/// when no rule a payer needs ends.
/// </summary>
[Feature(TaxationConstants.Feature.IncomeTax)]
public sealed class IncomeTaxRulesEndingViewComponent : ViewComponent
{
    private readonly IIncomeTaxRulesEndingService _ending;
    private readonly IAuthorizationService _authorizationService;
    private readonly IShellFeaturesManager _shellFeaturesManager;

    /// <summary>
    /// Initializes a new instance of the <see cref="IncomeTaxRulesEndingViewComponent"/> class.
    /// </summary>
    /// <param name="ending">Finds the rules that end.</param>
    /// <param name="authorizationService">Decides who gets the links.</param>
    /// <param name="shellFeaturesManager">Says whether the site has the Recipes page.</param>
    public IncomeTaxRulesEndingViewComponent(IIncomeTaxRulesEndingService ending, IAuthorizationService authorizationService, IShellFeaturesManager shellFeaturesManager)
    {
        _ending = ending;
        _authorizationService = authorizationService;
        _shellFeaturesManager = shellFeaturesManager;
    }

    /// <summary>
    /// Renders the banner.
    /// </summary>
    /// <param name="onRulesPage">Whether it is on the list of income tax rules itself, which then needs no link to it.</param>
    /// <returns>The view, or nothing.</returns>
    public async Task<IViewComponentResult> InvokeAsync(bool onRulesPage = false)
    {
        var ending = await _ending.ListAsync(HttpContext.RequestAborted);

        if (ending.Count == 0)
        {
            return Content(string.Empty);
        }

        var manages = await _authorizationService.AuthorizeAsync(UserClaimsPrincipal, TaxationPermissions.ManageIncomeTaxRules);

        return View(new IncomeTaxRulesEndingViewModel
        {
            Groups = [.. ending.GroupBy(rule => (rule.LastDay, rule.RecipeName)).Select(group => new IncomeTaxRulesEndingGroup
            {
                LastDay = group.Key.LastDay,
                RecipeName = group.Key.RecipeName,
                TaxCodes = [.. group.Select(rule => rule.TaxCode)],
            })],
            LinksToRules = manages && !onRulesPage,
            LinksToRecipes = manages && (await _shellFeaturesManager.GetEnabledFeaturesAsync()).Any(feature => feature.Id == "OrchardCore.Recipes"),
        });
    }
}
