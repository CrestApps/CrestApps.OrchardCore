using CrestApps.OrchardCore.Payroll.Models;

namespace CrestApps.OrchardCore.Payroll.Core.Calculation;

/// <summary>
/// What a pay input pays, the rule every reader of pay inputs shares (the export and the calculation).
/// </summary>
public static class PayInputAmount
{
    /// <summary>
    /// Works out what an input pays, not rounded: its amount; else nothing for unpaid time; else the premium for each
    /// hour of a code with a premium (the hours are paid by another line); else the hours times the rate times the
    /// code's multiplier.
    /// </summary>
    /// <param name="input">The input.</param>
    /// <param name="code">Its pay code.</param>
    /// <param name="rate">The rate when the input has none, or <see langword="null"/>.</param>
    /// <returns>The amount, or <see langword="null"/> when there is no rate.</returns>
    public static decimal? Of(PayInput input, PayCode code, decimal? rate = null)
    {
        ArgumentNullException.ThrowIfNull(input);

        if (input.Amount is { } amount)
        {
            return amount;
        }

        if (code is null)
        {
            return null;
        }

        if (code.Kind == PayCodeKinds.Unpaid)
        {
            return 0;
        }

        var hours = input.Hours ?? 0;

        if (code.PremiumPerHour is > 0)
        {
            return hours * code.PremiumPerHour.Value;
        }

        return (input.Rate ?? rate) is { } hourly ? hours * hourly * code.Multiplier : null;
    }
}
