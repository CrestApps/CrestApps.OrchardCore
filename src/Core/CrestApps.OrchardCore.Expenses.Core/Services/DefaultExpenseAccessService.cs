using System.Security.Claims;
using CrestApps.OrchardCore.Expenses.Models;
using CrestApps.OrchardCore.Expenses.Services;
using Microsoft.AspNetCore.Authorization;

namespace CrestApps.OrchardCore.Expenses.Core.Services;

/// <summary>
/// Who sees which expense reports (R12): every report with <see cref="ExpensesPermissions.ViewAllExpenses"/> (which
/// approving implies), else their own with <see cref="ExpensesPermissions.SubmitExpenses"/>. Only the report's own
/// person changes it, while it is a draft or rejected.
/// </summary>
public sealed class DefaultExpenseAccessService : IExpenseAccessService
{
    private readonly IAuthorizationService _authorizationService;

    /// <summary>
    /// Initializes a new instance of the <see cref="DefaultExpenseAccessService"/> class.
    /// </summary>
    /// <param name="authorizationService">The authorization service.</param>
    public DefaultExpenseAccessService(IAuthorizationService authorizationService)
    {
        _authorizationService = authorizationService;
    }

    /// <inheritdoc/>
    public async Task<ExpenseScope> GetScopeAsync(ClaimsPrincipal user, CancellationToken cancellationToken = default)
    {
        if (user?.Identity?.IsAuthenticated != true)
        {
            return null;
        }

        var userId = user.FindFirstValue(ClaimTypes.NameIdentifier);

        if (await _authorizationService.AuthorizeAsync(user, ExpensesPermissions.ViewAllExpenses))
        {
            return new ExpenseScope(true, userId);
        }

        if (string.IsNullOrEmpty(userId) || !await _authorizationService.AuthorizeAsync(user, ExpensesPermissions.SubmitExpenses))
        {
            return null;
        }

        return new ExpenseScope(false, userId);
    }

    /// <inheritdoc/>
    public async Task<bool> CanViewAsync(ClaimsPrincipal user, ExpenseReport report, CancellationToken cancellationToken = default)
    {
        if (report is null || await GetScopeAsync(user, cancellationToken) is not { } scope)
        {
            return false;
        }

        return scope.All || string.Equals(scope.UserId, report.UserId, StringComparison.Ordinal);
    }

    /// <inheritdoc/>
    public async Task<bool> CanEditAsync(ClaimsPrincipal user, ExpenseReport report, CancellationToken cancellationToken = default)
        => report is not null
            && report.Status is ExpenseReportStatus.Draft or ExpenseReportStatus.Rejected
            && string.Equals(user?.FindFirstValue(ClaimTypes.NameIdentifier), report.UserId, StringComparison.Ordinal)
            && await _authorizationService.AuthorizeAsync(user, ExpensesPermissions.SubmitExpenses);
}
