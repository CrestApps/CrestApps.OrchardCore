using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.Taxation.Models;
using CrestApps.OrchardCore.Taxation.Services;
using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.Payroll.Core.TaxForms;

/// <summary>
/// Checks the day a payroll form is due: up to 12 months after its period, on a day a month can have.
/// </summary>
public sealed class PayrollTaxFormValidator : ITaxFormValidator
{
    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="PayrollTaxFormValidator"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public PayrollTaxFormValidator(IStringLocalizer<PayrollTaxFormValidator> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc />
    public string Source => PayrollConstants.TaxFormSource;

    /// <inheritdoc />
    public IEnumerable<(string Setting, string Message)> Validate(TaxForm form)
    {
        var settings = form.GetPayrollSettings();

        if (settings.DueMonths is < 0 or > 12)
        {
            yield return (nameof(PayrollTaxFormSettings.DueMonths), S["A form is due 0 to 12 months after its period."]);
        }

        if (settings.DueDay is < 1 or > 31)
        {
            yield return (nameof(PayrollTaxFormSettings.DueDay), S["The day a form is due is from 1 to 31."]);
        }

        if ((settings.Quarters ?? []).Any(quarter => quarter is < 1 or > 4))
        {
            yield return (nameof(PayrollTaxFormSettings.Quarters), S["The quarters of a form are from 1 to 4."]);
        }

        if ((settings.DepositSchedules ?? []).FirstOrDefault(schedule => !DepositSchedules.All.Contains(schedule, StringComparer.OrdinalIgnoreCase)) is { } unknown)
        {
            yield return (nameof(PayrollTaxFormSettings.DepositSchedules), S["There is no deposit schedule {0}.", unknown]);
        }
    }
}
