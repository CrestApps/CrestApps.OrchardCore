using CrestApps.OrchardCore.Expenses.Models;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.Extensions.Localization;
using OrchardCore;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;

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
