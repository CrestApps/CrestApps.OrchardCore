using System.Security.Claims;
using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.Payroll.Services;
using CrestApps.OrchardCore.Payroll.ViewModels;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.Extensions.Options;
using OrchardCore.DisplayManagement;
using OrchardCore.DisplayManagement.ModelBinding;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Payroll.Services;

/// <summary>
/// The employer a payroll page is about: the company, or with Multiple Employers the one chosen of those the user may
/// work with.
/// </summary>
public sealed class PayrollEmployerPicker
{
    private readonly IPayrollScopeService _scope;
    private readonly IEmployerManager _employers;
    private readonly IPayrollCompanyService _company;
    private readonly IDisplayManager<PayrollEmployerFilter> _filterDisplay;
    private readonly IUpdateModelAccessor _updateModelAccessor;
    private readonly PayrollEmployerOptions _employerOptions;

    /// <summary>
    /// Initializes a new instance of the <see cref="PayrollEmployerPicker"/> class.
    /// </summary>
    /// <param name="scope">Says which employers a user may work with.</param>
    /// <param name="employers">The employers.</param>
    /// <param name="company">The site's own company.</param>
    /// <param name="filterDisplay">Displays the picker.</param>
    /// <param name="updateModelAccessor">The update model accessor.</param>
    /// <param name="employerOptions">Whether the site has several employers.</param>
    public PayrollEmployerPicker(
        IPayrollScopeService scope,
        IEmployerManager employers,
        IPayrollCompanyService company,
        IDisplayManager<PayrollEmployerFilter> filterDisplay,
        IUpdateModelAccessor updateModelAccessor,
        IOptions<PayrollEmployerOptions> employerOptions)
    {
        _scope = scope;
        _employers = employers;
        _company = company;
        _filterDisplay = filterDisplay;
        _updateModelAccessor = updateModelAccessor;
        _employerOptions = employerOptions.Value;
    }

    /// <summary>
    /// Gets the employers a user has a permission for, and the one chosen: the only one, or the one asked for.
    /// </summary>
    /// <param name="user">The user.</param>
    /// <param name="permission">The permission.</param>
    /// <param name="employerId">The employer asked for.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The employers, <see langword="null"/> when the user has the permission for none, and the one chosen.</returns>
    public async Task<(IReadOnlyList<Employer> Employers, Employer Chosen)> PickAsync(ClaimsPrincipal user, Permission permission, string employerId, CancellationToken cancellationToken = default)
    {
        var scope = await _scope.GetScopeAsync(user, permission, cancellationToken);

        if (scope.IsEmpty)
        {
            return (null, null);
        }

        // The company's own payroll is the company's; Multiple Employers offers every employer in the user's scope.
        IEnumerable<Employer> candidates = _employerOptions.MultipleEmployers
            ? await _employers.GetAllAsync(cancellationToken)
            : await _company.GetCompanyAsync(cancellationToken) is { } company ? [company] : [];
        var employers = candidates
            .Where(employer => scope.All || scope.EmployerIds.Contains(employer.ItemId))
            .OrderBy(employer => employer.Name, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
        var chosen = employers.FirstOrDefault(employer => employer.ItemId == employerId) ?? (employers.Count == 1 ? employers[0] : null);

        return (employers, chosen);
    }

    /// <summary>
    /// Builds the picker Multiple Employers places on the page, or nothing for the company's own payroll.
    /// </summary>
    /// <param name="employers">The employers.</param>
    /// <param name="chosen">The one chosen.</param>
    /// <param name="displayType">Where it is shown, a <see cref="PayrollEmployerFilterDisplayTypes"/> value.</param>
    /// <returns>The shape.</returns>
    public Task<IShape> BuildAsync(IReadOnlyList<Employer> employers, Employer chosen, string displayType)
        => _filterDisplay.BuildDisplayAsync(new PayrollEmployerFilter
        {
            EmployerId = chosen?.ItemId,
            Employers = Options(employers, chosen?.ItemId),
        }, _updateModelAccessor.ModelUpdater, displayType);

    /// <summary>
    /// Gets the employers as the items of a list.
    /// </summary>
    /// <param name="employers">The employers.</param>
    /// <param name="selected">The one chosen.</param>
    /// <returns>The items.</returns>
    public static List<SelectListItem> Options(IEnumerable<Employer> employers, string selected)
        => [.. employers.Select(employer => new SelectListItem(employer.Name, employer.ItemId, employer.ItemId == selected))];
}
