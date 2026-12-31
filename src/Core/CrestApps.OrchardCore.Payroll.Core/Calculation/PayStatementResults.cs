using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.Payroll.Services;

namespace CrestApps.OrchardCore.Payroll.Core.Calculation;

/// <summary>
/// Writes what a calculation worked out on a pay statement.
/// </summary>
internal static class PayStatementResults
{
    /// <summary>
    /// Writes the lines, payments, warnings, hours and totals.
    /// </summary>
    /// <param name="context">The finished calculation.</param>
    /// <param name="statement">The statement.</param>
    public static void Write(PayCalculationContext context, PayStatement statement)
    {
        var hours = SalariedHours.Of(context);

        statement.Currency = context.Currency;
        statement.Lines = [.. context.Lines];
        statement.Payments = [.. context.Payments];
        statement.Warnings = [.. context.Warnings];
        statement.SalariedHours = hours.Count > 0 ? hours.Sum(part => part.Hours) : null;
        statement.SalariedHoursWorked = hours.Count > 0 ? hours.Sum(part => part.Worked) : null;
        statement.Gross = context.Gross;
        statement.Net = context.Round(context.Net);
    }
}
