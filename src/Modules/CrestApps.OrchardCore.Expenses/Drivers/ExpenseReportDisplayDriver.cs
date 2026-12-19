using CrestApps.OrchardCore.Expenses.Models;
using CrestApps.OrchardCore.Expenses.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore;
using OrchardCore.DisplayManagement.Entities;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Localization;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.Expenses.Drivers;

/// <summary>
/// Shows an expense report in its lists (List and Grid layouts).
/// </summary>
public sealed class ExpenseReportDisplayDriver : DisplayDriver<ExpenseReport>
{
    /// <inheritdoc/>
    public override Task<IDisplayResult> DisplayAsync(ExpenseReport report, BuildDisplayContext context)
    {
        if (!ExpenseRows.IsRow(context))
        {
            return Task.FromResult<IDisplayResult>(null);
        }

        ExpenseRows.Mark(context, $"{report.Number} {report.Title} {report.UserName}");

        return CombineAsync(
            View("ExpenseReport_Checkbox_SummaryAdmin", report).Location("Checkbox:1"),
            View("ExpenseReport_Fields_SummaryAdmin", report)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Content:1")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Name:1"),
            View("ExpenseReport_Tags_SummaryAdmin", report)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Tags:5")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Details:5"),
            View("ExpenseReport_Total_SummaryAdmin", report)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Meta:5")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Amount:5"),
            View("ExpenseReport_Buttons_SummaryAdmin", report).Location("Actions:5"));
    }
}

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

/// <summary>
/// The names of the expense report statuses and payment methods.
/// </summary>
internal static class ExpenseNames
{
    public static string Status(IStringLocalizer S, ExpenseReportStatus status)
        => status switch
        {
            ExpenseReportStatus.Draft => S["Draft"],
            ExpenseReportStatus.Submitted => S["Submitted"],
            ExpenseReportStatus.Approved => S["Approved"],
            ExpenseReportStatus.Rejected => S["Rejected"],
            _ => S["Reimbursed"],
        };

    public static List<SelectListItem> PaymentMethods(IStringLocalizer S, ExpensePaymentMethod selected)
        =>
        [
            new(S["Paid personally (reimbursed)"], nameof(ExpensePaymentMethod.Personal), selected == ExpensePaymentMethod.Personal),
            new(S["Company card"], nameof(ExpensePaymentMethod.CompanyCard), selected == ExpensePaymentMethod.CompanyCard),
        ];
}
