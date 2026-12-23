using CrestApps.OrchardCore.Banking.BankDebits.Models;
using OrchardCore;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Shapes;
using OrchardCore.DisplayManagement.Views;

namespace CrestApps.OrchardCore.Banking.BankDebits.Drivers;

/// <summary>
/// Shows a bank debit in the list and on its page.
/// </summary>
internal sealed class BankDebitDisplayDriver : DisplayDriver<BankDebit>
{
    /// <inheritdoc />
    public override Task<IDisplayResult> DisplayAsync(BankDebit debit, BuildDisplayContext context)
    {
        if (context.DisplayType == OrchardCoreConstants.DisplayType.Detail)
        {
            return CombineAsync(
                View("BankDebit_Fields_Detail", debit).Location(OrchardCoreConstants.DisplayType.Detail, "Content:1"),
                View("BankDebit_Presentments_Detail", debit).Location(OrchardCoreConstants.DisplayType.Detail, "Content:20"));
        }

        if (context.DisplayType is not (OrchardCoreConstants.DisplayType.SummaryAdmin or OrchardCoreConstants.DisplayType.SummaryAdminGrid))
        {
            return Task.FromResult<IDisplayResult>(null);
        }

        if (context.Shape is Shape rowShape)
        {
            rowShape.Classes.Add("item");
        }

        return CombineAsync(
            View("BankDebit_Fields_SummaryAdmin", debit)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Content:1")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Name:1"),
            View("BankDebit_Tags_SummaryAdmin", debit)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Tags:5")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Status:5"),
            View("BankDebit_Description_SummaryAdmin", debit)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Description:5")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Details:5"),
            View("BankDebit_Buttons_SummaryAdmin", debit).Location("Actions:5"),
            View("BankDebit_ActionsMenu_SummaryAdmin", debit).Location("ActionsMenu:10"));
    }
}
