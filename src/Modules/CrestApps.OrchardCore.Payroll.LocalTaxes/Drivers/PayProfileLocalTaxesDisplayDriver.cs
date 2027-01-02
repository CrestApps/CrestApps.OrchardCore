using CrestApps.OrchardCore.Payroll.LocalTaxes.ViewModels;
using CrestApps.OrchardCore.Payroll.Models;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.Payroll.LocalTaxes.Drivers;

/// <summary>
/// The link from a pay profile to the page that suggests its local tax codes.
/// </summary>
internal sealed class PayProfileLocalTaxesDisplayDriver : DisplayDriver<EmployeePayProfile>
{
    private static readonly LocalizationSource _cardSource = LocalizationSource.Create<PayProfileLocalTaxesDisplayDriver>("Local taxes");

    public override IDisplayResult Edit(EmployeePayProfile profile, BuildEditorContext context)
        => context.IsNew || context.GroupId == PayrollConstants.MyPayEditorGroup
            ? null
            : Initialize<PayProfileLocalTaxesViewModel>("PayProfileLocalTaxes_Edit", model => model.ProfileId = profile.ItemId)
                .Location(l => l.Zone("Content", "5").Card(_cardSource, "57"));
}
