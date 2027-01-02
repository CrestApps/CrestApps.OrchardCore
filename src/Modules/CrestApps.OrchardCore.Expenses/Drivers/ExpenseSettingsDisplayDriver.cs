using CrestApps.OrchardCore.Expenses.Models;
using CrestApps.OrchardCore.Expenses.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.DisplayManagement.Entities;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Localization;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.Expenses.Drivers;

/// <summary>
/// Edits the expense settings under Settings &gt; Expenses.
/// </summary>
public sealed class ExpenseSettingsDisplayDriver : SiteDisplayDriver<ExpenseSettings>
{
    private static readonly LocalizationSource _expensesSource = LocalizationSource.Create<ExpenseSettingsDisplayDriver>("Expenses");

    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly IAuthorizationService _authorizationService;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="ExpenseSettingsDisplayDriver"/> class.
    /// </summary>
    public ExpenseSettingsDisplayDriver(
        IHttpContextAccessor httpContextAccessor,
        IAuthorizationService authorizationService,
        IStringLocalizer<ExpenseSettingsDisplayDriver> stringLocalizer)
    {
        _httpContextAccessor = httpContextAccessor;
        _authorizationService = authorizationService;
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    protected override string SettingsGroupId
        => ExpensesConstants.SettingsGroupId;

    /// <inheritdoc/>
    public override IDisplayResult Edit(ISite site, ExpenseSettings settings, BuildEditorContext context)
        => Initialize<ExpenseSettingsViewModel>("ExpenseSettings_Edit", async model =>
        {
            model.DuplicateWindowDays = settings.DuplicateWindowDays;
            model.ReimbursementPayCodeId = settings.ReimbursementPayCodeId;

            // With Payroll on, reimbursements are paid on a pay code of the Reimbursement kind.
            if (_httpContextAccessor.HttpContext?.RequestServices.GetService<CrestApps.OrchardCore.Payroll.Services.IPayCodeManager>() is { } codes)
            {
                model.PayCodes = [.. (await codes.GetAllAsync())
                    .Where(code => code.Enabled && code.Kind == CrestApps.OrchardCore.Payroll.Models.PayCodeKinds.Reimbursement)
                    .OrderBy(code => code.Name, StringComparer.CurrentCultureIgnoreCase)
                    .Select(code => new SelectListItem(code.Name, code.ItemId, code.ItemId == settings.ReimbursementPayCodeId))];
            }
        }).Location(l => l.Zone("Content", "1").Card(_expensesSource, "10"))
        .RenderWhen(() => _authorizationService.AuthorizeAsync(_httpContextAccessor.HttpContext?.User, ExpensesPermissions.ManageExpensePolicies))
        .OnGroup(SettingsGroupId);

    /// <inheritdoc/>
    public override async Task<IDisplayResult> UpdateAsync(ISite site, ExpenseSettings settings, UpdateEditorContext context)
    {
        if (!await _authorizationService.AuthorizeAsync(_httpContextAccessor.HttpContext?.User, ExpensesPermissions.ManageExpensePolicies))
        {
            return null;
        }

        var model = new ExpenseSettingsViewModel();

        await context.Updater.TryUpdateModelAsync(model, Prefix);

        settings.DuplicateWindowDays = Math.Clamp(model.DuplicateWindowDays, 0, 31);
        settings.ReimbursementPayCodeId = string.IsNullOrWhiteSpace(model.ReimbursementPayCodeId) ? null : model.ReimbursementPayCodeId;

        return Edit(site, settings, context);
    }
}
