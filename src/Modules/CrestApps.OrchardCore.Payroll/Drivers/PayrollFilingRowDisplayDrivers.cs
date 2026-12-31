using CrestApps.OrchardCore.Payroll.Core.TaxForms;
using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.Payroll.Services;
using CrestApps.OrchardCore.Payroll.ViewModels;
using CrestApps.OrchardCore.Taxation.Services;
using Microsoft.Extensions.Localization;
using OrchardCore;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Shapes;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.Payroll.Drivers;

/// <summary>
/// The rows of the liability periods.
/// </summary>
internal sealed class TaxLiabilityPeriodDisplayDriver : DisplayDriver<TaxLiabilityPeriod>
{
    public override Task<IDisplayResult> DisplayAsync(TaxLiabilityPeriod period, BuildDisplayContext context)
    {
        if (context.DisplayType is not (OrchardCoreConstants.DisplayType.SummaryAdmin or OrchardCoreConstants.DisplayType.SummaryAdminGrid))
        {
            return Task.FromResult<IDisplayResult>(null);
        }

        if (context.Shape is Shape rowShape)
        {
            rowShape.Classes.Add("item");
        }

        return CombineAsync(
            View("TaxLiabilityPeriod_Fields_SummaryAdmin", period)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Content:1")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Name:1"),
            View("TaxLiabilityPeriod_Tags_SummaryAdmin", period)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Tags:5")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Details:5"),
            View("TaxLiabilityPeriod_Buttons_SummaryAdmin", period).Location("Actions:5"));
    }
}

/// <summary>
/// The rows of the deposits.
/// </summary>
internal sealed class TaxDepositDisplayDriver : DisplayDriver<TaxDeposit>
{
    public override Task<IDisplayResult> DisplayAsync(TaxDeposit deposit, BuildDisplayContext context)
    {
        if (context.DisplayType is not (OrchardCoreConstants.DisplayType.SummaryAdmin or OrchardCoreConstants.DisplayType.SummaryAdminGrid))
        {
            return Task.FromResult<IDisplayResult>(null);
        }

        if (context.Shape is Shape rowShape)
        {
            rowShape.Classes.Add("item");
        }

        return CombineAsync(
            View("TaxDeposit_Fields_SummaryAdmin", deposit)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Content:1")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Name:1"),
            View("TaxDeposit_ActionsMenu_SummaryAdmin", deposit).Location("ActionsMenu:10"));
    }
}

/// <summary>
/// The rows of a person's tax forms in My Pay.
/// </summary>
internal sealed class MyPayTaxFormDisplayDriver : DisplayDriver<MyPayTaxFormViewModel>
{
    public override Task<IDisplayResult> DisplayAsync(MyPayTaxFormViewModel form, BuildDisplayContext context)
    {
        if (context.DisplayType is not (OrchardCoreConstants.DisplayType.SummaryAdmin or OrchardCoreConstants.DisplayType.SummaryAdminGrid))
        {
            return Task.FromResult<IDisplayResult>(null);
        }

        if (context.Shape is Shape rowShape)
        {
            rowShape.Classes.Add("item");
        }

        return CombineAsync(
            View("MyPayTaxForm_Fields_SummaryAdmin", form)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Content:1")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Name:1"),
            View("MyPayTaxForm_Buttons_SummaryAdmin", form).Location("Actions:5"));
    }
}

/// <summary>
/// The rows of the filings.
/// </summary>
internal sealed class PayrollFilingDisplayDriver : DisplayDriver<PayrollFiling>
{
    private readonly PayrollNames _names;
    private readonly ITaxFormManager _forms;
    private readonly IStringLocalizerFactory _localizerFactory;
    private Dictionary<string, string> _formNames;

    public PayrollFilingDisplayDriver(PayrollNames names, ITaxFormManager forms, IStringLocalizerFactory localizerFactory)
    {
        _names = names;
        _forms = forms;
        _localizerFactory = localizerFactory;
    }

    public override async Task<IDisplayResult> DisplayAsync(PayrollFiling filing, BuildDisplayContext context)
    {
        if (context.DisplayType is not (OrchardCoreConstants.DisplayType.SummaryAdmin or OrchardCoreConstants.DisplayType.SummaryAdminGrid))
        {
            return null;
        }

        var employer = await _names.EmployerAsync(filing.EmployerId);
        var form = await FormNameAsync(filing.Form);

        if (context.Shape is Shape rowShape)
        {
            rowShape.Classes.Add("item");
            rowShape.Attributes["data-filter-value"] = $"{filing.Form} {form} {filing.Period} {employer}".ToLowerInvariant();
        }

        return Combine(
            Initialize<PayrollFilingRowViewModel>("PayrollFiling_Fields_SummaryAdmin", model =>
            {
                model.Filing = filing;
                model.FormName = form;
                model.EmployerName = employer;
            })
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Content:1")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Name:1"),
            View("PayrollFiling_Tags_SummaryAdmin", filing)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Tags:5")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Details:5"),
            View("PayrollFiling_Buttons_SummaryAdmin", filing).Location("Actions:5"));
    }

    // The form's title, or the short name a filing keeps when the form was removed. Read once for all the rows.
    private async Task<string> FormNameAsync(string form)
    {
        _formNames ??= (await _forms.ListBySourceAsync(PayrollConstants.TaxFormSource))
            .Where(candidate => !string.IsNullOrEmpty(candidate.Name) && !string.IsNullOrEmpty(candidate.DisplayName))
            .GroupBy(candidate => candidate.Name, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(group => group.Key, group => _localizerFactory.Localize(LocalizationSource.Create<PayrollTaxFormFiling>(group.First().DisplayName)).Value, StringComparer.OrdinalIgnoreCase);

        return form is null ? null : _formNames.GetValueOrDefault(form, form);
    }
}
