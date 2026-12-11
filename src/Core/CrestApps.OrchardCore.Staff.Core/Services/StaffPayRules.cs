using System.Globalization;
using CrestApps.OrchardCore.Staff.Models;

namespace CrestApps.OrchardCore.Staff.Services;

/// <summary>
/// The rules of a staff member's pay, shared by the staff editor's Pay card and the AI tool that sets pay, so both
/// accept and store the same thing: Hourly or Salary (per unit is saved as hourly), dated hourly rates (optionally per
/// kind of work) and yearly salaries of zero or more, no two rows on the same first day, an hourly cost of zero or
/// more, and a commission from 0 to 100 percent. Amounts are read with the invariant culture and kept to four decimals.
/// </summary>
public static class StaffPayRules
{
    /// <summary>
    /// The decimals an amount keeps.
    /// </summary>
    public const int Decimals = 4;

    /// <summary>
    /// Reads an amount typed with the invariant culture, such as 25.50.
    /// </summary>
    /// <param name="value">The text.</param>
    /// <returns>The amount rounded to <see cref="Decimals"/> places, or <see langword="null"/> when it is empty or not a number.</returns>
    public static decimal? Parse(string value)
        => !string.IsNullOrWhiteSpace(value) && decimal.TryParse(value.Trim(), NumberStyles.AllowDecimalPoint | NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var number)
            ? Round(number)
            : null;

    /// <summary>
    /// Rounds an amount to <see cref="Decimals"/> places.
    /// </summary>
    /// <param name="value">The amount.</param>
    /// <returns>The rounded amount.</returns>
    public static decimal Round(decimal value)
        => Math.Round(value, Decimals, MidpointRounding.AwayFromZero);

    /// <summary>
    /// Writes an amount with the invariant culture.
    /// </summary>
    /// <param name="value">The amount.</param>
    /// <returns>The text, or <see langword="null"/>.</returns>
    public static string Text(decimal? value)
        => value?.ToString("0.####", CultureInfo.InvariantCulture);

    /// <summary>
    /// Gets the basis the Pay card offers for a stored one: per unit was paid exactly like hourly, so it is hourly.
    /// </summary>
    /// <param name="basis">The stored basis.</param>
    /// <returns>Hourly or Salary.</returns>
    public static StaffPayBasis Offered(StaffPayBasis basis)
        => basis == StaffPayBasis.Salary ? StaffPayBasis.Salary : StaffPayBasis.Hourly;

    /// <summary>
    /// Checks the pay a person would get.
    /// </summary>
    /// <param name="rates">The dated hourly rates.</param>
    /// <param name="salaries">The dated yearly salaries.</param>
    /// <param name="hourlyCost">The loaded cost of an hour, or <see langword="null"/>.</param>
    /// <param name="commissionRate">The commission percent, or <see langword="null"/>.</param>
    /// <returns>What is wrong; empty when the pay can be saved.</returns>
    public static IReadOnlyList<StaffPayProblem> Validate(IEnumerable<StaffPayRate> rates, IEnumerable<StaffSalary> salaries, decimal? hourlyCost, decimal? commissionRate)
    {
        var rateList = (rates ?? []).Where(rate => rate is not null).ToList();
        var salaryList = (salaries ?? []).Where(salary => salary is not null).ToList();
        var problems = new List<StaffPayProblem>();

        if (rateList.Any(rate => rate.HourlyRate < 0))
        {
            problems.Add(StaffPayProblem.NegativeRate);
        }

        if (salaryList.Any(salary => salary.AnnualAmount < 0))
        {
            problems.Add(StaffPayProblem.NegativeSalary);
        }

        if (rateList.GroupBy(rate => (rate.EffectiveFrom, rate.ActivityCodeId)).Any(group => group.Count() > 1)
            || salaryList.GroupBy(salary => salary.EffectiveFrom).Any(group => group.Count() > 1))
        {
            problems.Add(StaffPayProblem.SameFirstDay);
        }

        if (hourlyCost is < 0)
        {
            problems.Add(StaffPayProblem.NegativeHourlyCost);
        }

        if (commissionRate is not null and (< 0 or > 100))
        {
            problems.Add(StaffPayProblem.CommissionOutOfRange);
        }

        return problems;
    }

    /// <summary>
    /// Builds the pay to store, as the Pay card saves it: the currency kept from before (payroll pays in the employer's
    /// currency; a code saved before the field was dropped stays), and the undated salary dropped, since the dated rows
    /// are the record.
    /// </summary>
    /// <param name="existing">The pay stored before, or <see langword="null"/>.</param>
    /// <param name="basis">The basis; per unit is stored as hourly.</param>
    /// <param name="hourlyCost">The loaded cost of an hour, or <see langword="null"/>.</param>
    /// <param name="commissionRate">The commission percent, or <see langword="null"/>.</param>
    /// <param name="rates">The dated hourly rates.</param>
    /// <param name="salaries">The dated yearly salaries.</param>
    /// <returns>The pay.</returns>
    public static StaffPayRates Build(StaffPayRates existing, StaffPayBasis basis, decimal? hourlyCost, decimal? commissionRate, IEnumerable<StaffPayRate> rates, IEnumerable<StaffSalary> salaries)
        => new()
        {
            PayBasis = Offered(basis),
            Currency = existing?.Currency,
            HourlyCost = hourlyCost is { } cost ? Round(cost) : null,
            CommissionRate = commissionRate is { } commission ? Round(commission) : null,
            Rates = [.. (rates ?? []).Where(rate => rate is not null).OrderBy(rate => rate.EffectiveFrom).Select(rate => new StaffPayRate
            {
                EffectiveFrom = rate.EffectiveFrom,
                HourlyRate = Round(rate.HourlyRate),
                ActivityCodeId = string.IsNullOrWhiteSpace(rate.ActivityCodeId) ? null : rate.ActivityCodeId.Trim(),
            })],
            Salaries = [.. (salaries ?? []).Where(salary => salary is not null).OrderBy(salary => salary.EffectiveFrom).Select(salary => new StaffSalary
            {
                EffectiveFrom = salary.EffectiveFrom,
                AnnualAmount = Round(salary.AnnualAmount),
            })],
            AnnualSalary = null,
        };
}

/// <summary>
/// What keeps a staff member's pay from being saved.
/// </summary>
public enum StaffPayProblem
{
    /// <summary>
    /// An hourly rate is below zero.
    /// </summary>
    NegativeRate,

    /// <summary>
    /// A yearly salary is below zero.
    /// </summary>
    NegativeSalary,

    /// <summary>
    /// Two rates of the same kind of work, or two salaries, start on the same day.
    /// </summary>
    SameFirstDay,

    /// <summary>
    /// The hourly cost is below zero.
    /// </summary>
    NegativeHourlyCost,

    /// <summary>
    /// The commission is not a percent from 0 to 100.
    /// </summary>
    CommissionOutOfRange,
}
