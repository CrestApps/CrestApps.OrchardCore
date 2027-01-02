using System.Globalization;
using System.Text.Json.Nodes;
using CrestApps.OrchardCore.Payroll.Core;
using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.TaxBandits.Models;
using CrestApps.OrchardCore.Taxation.Models;
using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.TaxBandits.Services;

/// <summary>
/// Writes a state's return the way TaxBandits takes it, and says what it can't take of one.
/// </summary>
internal abstract class TaxBanditsStateFormWriter
{
    private const int NameLength = 20;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="TaxBanditsStateFormWriter"/> class.
    /// </summary>
    /// <param name="filing">The filing.</param>
    /// <param name="employer">The employer.</param>
    /// <param name="detail">The pay runs behind the filing.</param>
    /// <param name="options">The choices made for the submission.</param>
    /// <param name="problems">Where to add what is missing or can't be sent.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    protected TaxBanditsStateFormWriter(PayrollFiling filing, Employer employer, TaxBanditsStateDetail detail, IReadOnlyDictionary<string, string> options, IList<string> problems, IStringLocalizer stringLocalizer)
    {
        Filing = filing;
        Employer = employer;
        Detail = detail;
        Options = options;
        Problems = problems;
        S = stringLocalizer;
    }

    /// <summary>
    /// Gets the filing.
    /// </summary>
    protected PayrollFiling Filing { get; }

    /// <summary>
    /// Gets the employer.
    /// </summary>
    protected Employer Employer { get; }

    /// <summary>
    /// Gets the pay runs behind the filing.
    /// </summary>
    protected TaxBanditsStateDetail Detail { get; }

    /// <summary>
    /// Gets the choices made for the submission.
    /// </summary>
    protected IReadOnlyDictionary<string, string> Options { get; }

    /// <summary>
    /// Gets what is missing or can't be sent.
    /// </summary>
    protected IList<string> Problems { get; }

    /// <summary>
    /// Gets whether the employer deposits with the state every quarter.
    /// </summary>
    protected bool IsQuarterly
        => Detail.Schedule == DepositSchedules.Quarterly;

    /// <summary>
    /// Gets whether the employer deposits with the state every month.
    /// </summary>
    protected bool IsMonthly
        => Detail.Schedule == DepositSchedules.Monthly;

    /// <summary>
    /// Gets whether the employer deposits with the state twice a week.
    /// </summary>
    protected bool IsSemiWeekly
        => Detail.Schedule == DepositSchedules.SemiWeekly;

    /// <summary>
    /// Writes the return.
    /// </summary>
    /// <returns>The body of the call, without the tax ids of people.</returns>
    public JsonObject Write()
    {
        var formName = TaxBanditsStateReturns.NameOf(Filing.Form);
        var settings = Employer.GetTaxBanditsSettings();
        var business = new TaxBanditsBusinessWriter(Problems, S);
        var isNewYork = formName == TaxBanditsStateReturns.NewYork;
        var (name, form) = WriteForm();

        return new JsonObject
        {
            [TaxBanditsStateReturns.RecordsOf(formName)] = new JsonArray(new JsonObject
            {
                ["SequenceId"] = "1",
                ["ReturnHeader"] = new JsonObject
                {
                    // A yearly return goes with the last quarter.
                    ["Qtr"] = $"Q{(Filing.Quarter == 0 ? 4 : Filing.Quarter)}",
                    [isNewYork ? "TaxYr" : "TaxYear"] = Filing.Year.ToString(CultureInfo.InvariantCulture),
                    ["Business"] = isNewYork ? business.WriteSigner(Employer, settings, needsPin: false) : business.WriteState(Employer, settings),
                },
                ["ReturnData"] = new JsonObject { [name] = form },
            }),
        };
    }

    /// <summary>
    /// Writes the lines of the form.
    /// </summary>
    /// <returns>The form's name in the call, and its lines.</returns>
    protected abstract (string Name, JsonObject Form) WriteForm();

    /// <summary>
    /// Gets the name of the employer's deposit schedule, and says so when the form takes none such.
    /// </summary>
    /// <param name="twiceMonthly">The name of two deposits a month, when the form has it.</param>
    /// <returns>The name, or <see langword="null"/>.</returns>
    protected string ScheduleOf(string twiceMonthly)
        => Detail.Schedule switch
        {
            DepositSchedules.Quarterly => "QUARTERLY",
            DepositSchedules.Monthly => "MONTHLY",
            DepositSchedules.SemiWeekly => "SEMI_WEEKLY",
            DepositSchedules.TwiceMonthly when twiceMonthly is not null => twiceMonthly,
            _ => RefuseSchedule(),
        };

    /// <summary>
    /// Says that the form can't go with the employer's deposit schedule.
    /// </summary>
    /// <returns>Nothing: the form has no schedule.</returns>
    protected string RefuseSchedule()
    {
        Problems.Add(S["TaxBandits can't take this form on the employer's deposit schedule. Correct the schedule on its tax registration with the state if it is wrong, or file the form on the state's own site."]);

        return null;
    }

    /// <summary>
    /// Says that the form can't go with an overpayment.
    /// </summary>
    /// <param name="isOverpaid">Whether it is overpaid.</param>
    protected void RefuseOverpayment(bool isOverpaid)
    {
        if (isOverpaid)
        {
            Problems.Add(S["TaxBandits can't take this form with an overpayment: file it on the state's own site."]);
        }
    }

    /// <summary>
    /// Says why the form can't go when a line has an amount.
    /// </summary>
    /// <param name="line">The number of the line.</param>
    /// <param name="problem">Why.</param>
    protected void Refuse(string line, LocalizedString problem)
    {
        if (Line(line) != 0)
        {
            Problems.Add(problem);
        }
    }

    /// <summary>
    /// Says so when the pay days don't add up to a line: the lines were kept when the form was prepared, and the pay runs are read now.
    /// </summary>
    /// <param name="line">The number of the line.</param>
    /// <param name="withinDollar">Whether the line is in whole dollars.</param>
    protected void RequireDays(string line, bool withinDollar = false)
    {
        var total = Detail.Days.Sum(day => day.Amount);

        if (withinDollar ? Math.Round(total, 0, MidpointRounding.AwayFromZero) != Line(line) : Round(total) != Line(line))
        {
            Problems.Add(S["Line {0} says {1}, and the pay runs of the period add up to {2}. Prepare the form again.", line, Line(line), total]);
        }
    }

    /// <summary>
    /// Writes the tax of each pay day, by month of the quarter.
    /// </summary>
    /// <returns>The months.</returns>
    protected JsonObject Daily()
    {
        var months = new JsonObject();

        for (var month = 1; month <= 3; month++)
        {
            var days = Detail.Days.Where(day => MonthOf(day.Day) == month).ToList();

            if (days.Count > 0)
            {
                months[string.Create(CultureInfo.InvariantCulture, $"Month{month}TaxLiab")] = new JsonArray([.. days.Select(day => (JsonNode)new JsonObject
                {
                    ["Day"] = day.Day.Day.ToString(CultureInfo.InvariantCulture),
                    ["Amt"] = Round(day.Amount),
                })]);
            }
        }

        return months;
    }

    /// <summary>
    /// Writes an amount for each month of the quarter.
    /// </summary>
    /// <param name="name">The name, with the month's number in place of {0}.</param>
    /// <param name="amount">The amount.</param>
    /// <returns>The months.</returns>
    protected static JsonObject Monthly(string name, Func<int, decimal> amount)
        => new(Enumerable.Range(1, 3).Select(month => KeyValuePair.Create<string, JsonNode>(string.Format(CultureInfo.InvariantCulture, name, month), Round(amount(month)))));

    /// <summary>
    /// Adds amounts to others.
    /// </summary>
    /// <param name="target">Where to add them.</param>
    /// <param name="more">The amounts to add.</param>
    protected static void Add(JsonObject target, JsonObject more)
    {
        foreach (var (name, value) in more)
        {
            target[name] = value?.DeepClone();
        }
    }

    /// <summary>
    /// Gets the tax withheld in a month of the quarter.
    /// </summary>
    /// <param name="month">The month, from 1.</param>
    /// <returns>The tax.</returns>
    protected decimal OfMonth(int month)
        => Detail.Days.Where(day => MonthOf(day.Day) == month).Sum(day => day.Amount);

    /// <summary>
    /// Gets the month of the quarter, from 1.
    /// </summary>
    /// <param name="day">The day.</param>
    /// <returns>The month.</returns>
    protected static int MonthOf(DateOnly day)
        => ((day.Month - 1) % 3) + 1;

    /// <summary>
    /// Writes a day.
    /// </summary>
    /// <param name="day">The day.</param>
    /// <returns>The day as TaxBandits writes it.</returns>
    protected static string Date(DateOnly day)
        => day.ToString("MM/dd/yyyy", CultureInfo.InvariantCulture);

    /// <summary>
    /// Gets what was chosen to become of an overpayment.
    /// </summary>
    /// <param name="credit">The name of a credit on the next return.</param>
    /// <returns>The choice.</returns>
    protected string Overpayment(string credit)
        => Options?.GetValueOrDefault(TaxBanditsOptions.Overpayment) == TaxBanditsChoices.Refund ? TaxBanditsChoices.Refund : credit;

    /// <summary>
    /// Gets the employer's account with the state.
    /// </summary>
    /// <param name="category">The category of the tax.</param>
    /// <returns>The account, or <see langword="null"/>.</returns>
    protected string Account(string category = IncomeTaxCategories.IncomeTax)
    {
        var account = TaxBanditsAccounts.Find(Employer, Filing.Form[..5], category)?.AccountId?.Trim();

        if (string.IsNullOrEmpty(account))
        {
            Problems.Add(category == IncomeTaxCategories.Unemployment
                ? S["The employer has no unemployment insurance account for {0}: add the one the agency gave to its tax registrations.", Filing.Form[..5]]
                : S["The employer has no withholding account for {0}: add the one the agency gave to its tax registrations.", Filing.Form[..5]]);
        }

        return account;
    }

    /// <summary>
    /// Gets a line of the form.
    /// </summary>
    /// <param name="number">The number of the line.</param>
    /// <returns>The amount.</returns>
    protected decimal Line(string number)
        => Round(Filing.Boxes.GetValueOrDefault(number));

    /// <summary>
    /// Rounds to cents.
    /// </summary>
    /// <param name="amount">The amount.</param>
    /// <returns>The amount.</returns>
    protected static decimal Round(decimal amount)
        => Math.Round(amount, 2, MidpointRounding.AwayFromZero);

    /// <summary>
    /// Gets a line that counts.
    /// </summary>
    /// <param name="number">The number of the line.</param>
    /// <returns>The count.</returns>
    protected int Count(string number)
        => (int)Filing.Boxes.GetValueOrDefault(number);

    /// <summary>
    /// Gets the rate the state gave the employer for its unemployment insurance, and says so when it is missing.
    /// </summary>
    /// <returns>The rate, as a percent.</returns>
    protected decimal UnemploymentRate()
    {
        // A return without wages needs it too.
        if (Detail.UnemploymentRate is null)
        {
            Problems.Add(S["Enter the unemployment insurance rate the state gave the employer, tax code {0}, on the employer.", $"{Filing.Form[..5]}-SUI"]);
        }

        return Detail.UnemploymentRate ?? 0;
    }

    /// <summary>
    /// Writes a rate as a text.
    /// </summary>
    /// <param name="rate">The rate, as a percent.</param>
    /// <returns>The text.</returns>
    protected static string RateText(decimal rate)
        => rate.ToString("0.####", CultureInfo.InvariantCulture);

    /// <summary>
    /// Writes who a person is.
    /// </summary>
    /// <param name="person">The person.</param>
    /// <param name="sequence">The name of the field that tells the people of a return apart.</param>
    /// <param name="needsAddress">Whether the form has the person's address.</param>
    /// <returns>The person.</returns>
    protected JsonObject Person(TaxBanditsStatePerson person, string sequence, bool needsAddress = true)
    {
        var (first, middle, last, suffix) = PersonNames.Split(person.Name);

        if (person.Profile is null)
        {
            Problems.Add(S["{0} no longer has a pay profile, which has the tax id of the form.", person.Name]);
        }
        else if (needsAddress && !TaxBanditsText.IsComplete(person.Profile.HomeAddress))
        {
            Problems.Add(S["{0} needs a complete address in the United States on the pay profile, with a two-letter state and a ZIP code.", person.Name]);
        }

        if (string.IsNullOrEmpty(first) || string.IsNullOrEmpty(last) || first.Length > NameLength || last.Length > NameLength)
        {
            Problems.Add(S["{0} needs a first and a last name of at most {1} characters each.", person.Name, NameLength]);
        }

        return new JsonObject
        {
            // The tax id is added as it is sent, by the profile's id.
            [sequence] = person.Profile?.ItemId,
            ["SSN"] = null,
            ["FirstNm"] = first,
            ["MiddleNm"] = TaxBanditsText.Fit(middle, NameLength),
            ["LastNm"] = last,
            ["Suffix"] = suffix,
        };
    }

    /// <summary>
    /// Says so when the amounts of each person don't add up to a line.
    /// </summary>
    /// <param name="total">What they add up to.</param>
    /// <param name="line">The number of the line.</param>
    protected void RequirePeople(decimal total, string line)
    {
        if (Round(total) != Line(line))
        {
            Problems.Add(S["Line {0} says {1}, and the amounts of each employee add up to {2}. Prepare the form again.", line, Line(line), total]);
        }
    }
}
