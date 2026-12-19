using System.Security.Claims;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Approvals.Models;
using CrestApps.OrchardCore.Approvals.Services;
using CrestApps.OrchardCore.Approvals.ViewModels;
using CrestApps.OrchardCore.Products.Core.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.Extensions.Localization;
using OrchardCore.Admin;
using OrchardCore.Users;

namespace CrestApps.OrchardCore.Approvals.Controllers;

/// <summary>
/// Approvals › Policy Simulation: which policy a request would use and who would be asked to decide it, without
/// asking anyone or storing anything.
/// </summary>
[Admin]
public sealed class ApprovalSimulationController : Controller
{
    private readonly IAuthorizationService _authorizationService;
    private readonly IApprovalPolicySimulator _simulator;
    private readonly IApprovalTypeCatalog _types;
    private readonly INamedCatalogManager<ApprovalPolicy> _policies;
    private readonly UserManager<IUser> _userManager;
    private readonly IStringLocalizerFactory _localizerFactory;
    private readonly IProductCurrencyProvider _currencies;

    public ApprovalSimulationController(
        IAuthorizationService authorizationService,
        IApprovalPolicySimulator simulator,
        IApprovalTypeCatalog types,
        INamedCatalogManager<ApprovalPolicy> policies,
        UserManager<IUser> userManager,
        IStringLocalizerFactory localizerFactory,
        IEnumerable<IProductCurrencyProvider> currencies)
    {
        // Registered only when Products is on.
        _currencies = currencies.LastOrDefault();
        _authorizationService = authorizationService;
        _simulator = simulator;
        _types = types;
        _policies = policies;
        _userManager = userManager;
        _localizerFactory = localizerFactory;
    }

    [Admin("approvals/simulation", "ApprovalSimulation")]
    public async Task<IActionResult> Index([FromQuery] ApprovalSimulationViewModel model, [FromQuery] bool run = false)
    {
        if (!await _authorizationService.AuthorizeAsync(User, ApprovalsPermissions.ManageApprovalPolicies))
        {
            return Forbid();
        }

        model ??= new ApprovalSimulationViewModel();

        var types = _types.List();

        if (string.IsNullOrWhiteSpace(model.SubjectKind) && types.Count == 1)
        {
            model.SubjectKind = types[0].Name;
        }

        model.TypeOptions = [.. types.Select(type => new SelectListItem(
            type.DisplayName is null ? type.Name : _localizerFactory.Localize(type.DisplayName).Value,
            type.Name,
            string.Equals(type.Name, model.SubjectKind, StringComparison.OrdinalIgnoreCase)))];
        model.PolicyOptions = [.. (await _policies.GetAllAsync())
            .OrderBy(policy => policy.Title ?? policy.Name, StringComparer.OrdinalIgnoreCase)
            .Select(policy => new SelectListItem(policy.Title ?? policy.Name, policy.Name, string.Equals(policy.Name, model.Policy, StringComparison.OrdinalIgnoreCase)))];

        model.Currencies = await _currencies.GetSelectListAsync(model.Currency, HttpContext.RequestAborted);

        if (!run)
        {
            return View(model);
        }

        // The request would be asked by the chosen person, or by the one running the simulation.
        var requester = User;

        if (!string.IsNullOrWhiteSpace(model.RequesterUserId) && await _userManager.FindByIdAsync(model.RequesterUserId.Trim()) is { } chosen)
        {
            requester = new ClaimsPrincipal(new ClaimsIdentity(
                [new Claim(ClaimTypes.NameIdentifier, model.RequesterUserId.Trim()), new Claim(ClaimTypes.Name, chosen.UserName ?? string.Empty)],
                "Simulation"));
        }

        model.Result = await _simulator.SimulateAsync(new ApprovalSubmission
        {
            SubjectKind = model.SubjectKind,
            Policy = string.IsNullOrWhiteSpace(model.Policy) ? null : model.Policy.Trim(),
            Amount = model.Amount,
            Currency = string.IsNullOrWhiteSpace(model.Currency) ? null : model.Currency.Trim().ToUpperInvariant(),
            AccessScope = model.AccessScope,
            SubjectStaffMemberId = model.SubjectStaffMemberId,
        }, requester, HttpContext.RequestAborted);

        foreach (var userId in model.Result.Stages.SelectMany(stage => stage.Approvers).SelectMany(approver => new[] { approver.UserId, approver.OnBehalfOfUserId }).Where(id => !string.IsNullOrEmpty(id)).Distinct(StringComparer.Ordinal))
        {
            model.UserNames[userId] = (await _userManager.FindByIdAsync(userId))?.UserName ?? userId;
        }

        return View(model);
    }
}
