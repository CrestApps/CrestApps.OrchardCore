using System.Globalization;
using System.Text.Json.Nodes;
using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.TaxBandits.Models;
using CrestApps.OrchardCore.Taxation.Models;
using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.TaxBandits.Services;

/// <summary>
/// Writes the returns of the states that ask for totals only. Every shape is one the sandbox of TaxBandits took and gave back whole.
/// </summary>
internal sealed class TaxBanditsStateReturnWriter : TaxBanditsStateFormWriter
{
    private static readonly string[] _months = ["Jan", "Feb", "Mar", "Apr", "May", "Jun", "Jul", "Aug", "Sep", "Oct", "Nov", "Dec"];

    /// <summary>
    /// Initializes a new instance of the <see cref="TaxBanditsStateReturnWriter"/> class.
    /// </summary>
    /// <param name="filing">The filing.</param>
    /// <param name="employer">The employer.</param>
    /// <param name="detail">The pay runs behind the filing.</param>
    /// <param name="options">The choices made for the submission.</param>
    /// <param name="problems">Where to add what is missing or can't be sent.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public TaxBanditsStateReturnWriter(PayrollFiling filing, Employer employer, TaxBanditsStateDetail detail, IReadOnlyDictionary<string, string> options, IList<string> problems, IStringLocalizer stringLocalizer)
        : base(filing, employer, detail, options, problems, stringLocalizer)
    {
    }

    /// <inheritdoc/>
    protected override (string Name, JsonObject Form) WriteForm()
        => Filing.Form.ToUpperInvariant() switch
        {
            "US-AL-A1" => ("FormA1", Alabama()),
            "US-AZ-A1QRT" => ("FormA1QRT", Arizona()),
            "US-CT-CT941" => ("FormCT941", Connecticut()),
            "US-DC-FR900Q" => ("FormFR900Q", DistrictOfColumbia()),
            "US-GA-G7" => IsQuarterly ? ("FormG7Q", GeorgiaQuarterly()) : ("FormG7M", Georgia()),
            "US-IA-44095" => ("FormIA44095", Iowa()),
            "US-MN-QUARTER" or "US-MN-YEAR" => ("MNWHReport", Minnesota()),
            "US-NC-NC3" => ("FormNC3", NorthCarolina()),
            "US-OK-QUARTER" => ("FormWTH10001", Oklahoma()),
            "US-PA-W3" => ("FormW3R", Pennsylvania()),
            "US-SC-WH1605" => ("FormSC1605", SouthCarolina()),
            "US-SC-WH1606" => ("FormSC1606", SouthCarolinaYear()),
            "US-VA-VA5" => ("FormVA5Q", Virginia()),
            "US-VT-WHT436" => ("FormWHT436", Vermont()),
            _ => throw new InvalidOperationException($"'{Filing.Form}' is not a state's withholding return."),
        };

    private JsonObject Alabama()
    {
        Refuse("5", S["Line 5 takes off an overpayment of an earlier period, and TaxBandits asks which one: file it on the state's own site."]);
        RefuseOverpayment(Line("8") < 0);

        return new JsonObject
        {
            ["WHIdNum"] = Account(),
            ["IsFinalReturn"] = false,
            ["IsChangeOfAddr"] = false,
            ["NumOfEmp"] = Count("2"),
            ["TotTaxWH"] = Line("3"),
            ["TotTaxPaid"] = Line("4"),
            ["TotOverpaymentCrdt"] = 0,
            ["IsOverpayment"] = false,
            ["Penalty"] = Line("6"),
            ["Interest"] = Line("7"),
            ["BalanceDue"] = Line("8"),
            ["IsEmpOvertimeWagesExempt"] = false,
            // The employer pays it: nothing is taken from a bank account.
            ["PaymentType"] = Line("3") == 0 ? null : "EFT_Credit",
        };
    }

    private JsonObject Arizona()
    {
        RefuseOverpayment(Line("3.3") < 0);

        var form = new JsonObject
        {
            ["IsAmendedReturn"] = false,
            ["IsChangeOfAddr"] = false,
            ["IsFinalReturn"] = false,
            ["IsFiledBySurvEmployer"] = false,
            ["IsRecLocDiff"] = false,
            ["IsSuccEmployer"] = false,
            ["TotWages"] = Line("E"),
            ["NumOfEmp"] = Count("F"),
            ["DepositSchType"] = ScheduleOf(twiceMonthly: null),
            ["TotTaxLiab"] = Line("3.1"),
            ["TotTaxWH"] = Line("3.2"),
            ["TotWHDue"] = Line("3.3"),
        };

        if (!IsQuarterly)
        {
            var months = Monthly("TotMonth{0}Liab", month => Line($"B{month}"));

            months["TotTaxLiab"] = Line("B4");
            form["MonthlyTaxLiab"] = months;
        }

        if (IsSemiWeekly)
        {
            RequireDays("3.1");

            var days = Daily();

            foreach (var (name, amount) in Monthly("TotMonth{0}Liab", OfMonth).ToList())
            {
                days[name] = amount.DeepClone();
            }

            form["SemiWeeklyOrNxtDayTaxLiab"] = days;
        }

        return form;
    }

    // The form is in whole dollars, and the pay days have to add up to its line 3.
    private JsonObject Connecticut()
    {
        RequireDays("3", withinDollar: true);
        RefuseOverpayment(Line("7") < 0);

        if (Line("3") == 0 || Line("1") == 0)
        {
            Problems.Add(S["TaxBandits can't take this form without wages or tax withheld: file it on the state's own site."]);
        }

        var days = new List<(DateOnly Day, decimal Amount)>();
        var (exact, whole) = (0m, 0m);

        foreach (var (day, amount) in Detail.Days)
        {
            exact += amount;
            days.Add((day, Math.Round(exact, 0, MidpointRounding.AwayFromZero) - whole));
            whole += days[^1].Amount;
        }

        var form = new JsonObject
        {
            ["WHIdNum"] = Account(),
            ["IsNoPayroll"] = false,
            ["TotWages"] = Line("1"),
            ["TotCTWages"] = Line("2"),
            ["TotTaxWH"] = Line("3"),
            ["Overpayment"] = Line("4"),
            ["TotTaxPaid"] = Line("5"),
            ["TotPayment"] = Line("6"),
            ["TotWHDue"] = Line("7"),
            ["Penalty"] = Line("8a"),
            ["Interest"] = Line("8b"),
            ["TotPenaltyInterest"] = Line("8"),
            ["Credit"] = 0,
            ["Refund"] = 0,
            ["BalanceDue"] = Line("11"),
            ["PayPeriod"] = new JsonArray([.. days.Where(day => day.Amount != 0).Select(day => (JsonNode)new JsonObject
            {
                ["PayDate"] = Date(day.Day),
                [string.Create(CultureInfo.InvariantCulture, $"Month{MonthOf(day.Day)}Amt")] = day.Amount,
            })]),
            ["TotTaxLiab"] = whole,
        };

        Add(form, Monthly("TotMonth{0}TaxLiab", month => days.Where(day => MonthOf(day.Day) == month).Sum(day => day.Amount)));

        return form;
    }

    private JsonObject DistrictOfColumbia()
    {
        var form = new JsonObject
        {
            ["WHIdNum"] = Account(),
            ["IsBusinessClosed"] = false,
            ["IsDiffMailAddr"] = false,
            ["TotTaxWH"] = Line("1"),
            ["IsMonthlyPayer"] = IsMonthly,
            ["TotTaxPaid"] = Line("2"),
            ["TotWHDue"] = Line("3"),
            ["Overpayment"] = Line("4"),
            ["IsThirdPartyDesignee"] = false,
        };

        if (Line("4") > 0)
        {
            form["OverPaymentRecoveryType"] = Overpayment(TaxBanditsChoices.ApplyToNextReturn);
        }

        if (IsMonthly)
        {
            RequireDays("1");
            Add(form, Monthly("Month{0}TaxWH", OfMonth));
        }

        return form;
    }

    private JsonObject GeorgiaQuarterly()
    {
        var form = new JsonObject
        {
            ["WHIdNum"] = Account(),
            ["IsAmendedReturn"] = false,
            ["TotTaxWH"] = Line("B"),
            ["TaxAdj"] = Line("C"),
            ["TotWHDue"] = Line("D"),
            ["TotTaxPaid"] = Line("E"),
        };

        if (Line("C") != 0)
        {
            form["AdjDesc"] = TaxBanditsText.Fit(Options?.GetValueOrDefault(TaxBanditsOptions.Explanation), 99);

            if (form["AdjDesc"] is null)
            {
                Problems.Add(S["Line C has an adjustment: say what it corrects on the submission."]);
            }
        }

        return form;
    }

    private JsonObject Georgia()
    {
        Refuse("C", S["Line C has an adjustment, and TaxBandits asks which month it belongs to: file it on the state's own site."]);

        if (Detail.Deposits.Sum(deposit => deposit.Amount) != Line("E"))
        {
            Problems.Add(S["Line E says {0} was paid, and the deposits recorded for the quarter add up to {1}. The form asks for each month's payment: record the missing deposits and prepare the form again.", Line("E"), Detail.Deposits.Sum(deposit => deposit.Amount)]);
        }

        var form = new JsonObject
        {
            ["DepositSchTyp"] = IsSemiWeekly ? "SEMI_WEEKLY" : "MONTHLY",
            ["WHIdNum"] = Account(),
            ["IsAmendedReturn"] = false,
            // Asked for even without an adjustment.
            ["AdjDesc"] = "None",
            ["QuarterlyTot"] = Line("B"),
            ["TotTaxPaid"] = Line("E"),
        };

        if (!IsMonthly && !IsSemiWeekly)
        {
            RefuseSchedule();
        }

        for (var month = 1; month <= 3; month++)
        {
            form[string.Create(CultureInfo.InvariantCulture, $"Month{month}Tax")] = new JsonObject
            {
                ["TotTaxWH"] = Line($"B{month}"),
                ["TaxAdj"] = 0,
                ["TaxDue"] = Line($"B{month}"),
                ["TaxPaid"] = Round(Detail.Deposits.Where(deposit => MonthOf(deposit.PeriodEnd) == month).Sum(deposit => deposit.Amount)),
            };
        }

        if (IsSemiWeekly)
        {
            RequireDays("B");

            var days = Daily();

            Add(days, Monthly("TotMonth{0}TaxLiab", OfMonth));
            days["TotTaxLiab"] = Line("B");
            form["SemiWeeklyDepositor"] = days;
        }

        return form;
    }

    private JsonObject Iowa()
    {
        Refuse("3", S["Line 3 takes credits, and TaxBandits asks for the number of each one's certificate: file it on the state's own site."]);

        var form = new JsonObject
        {
            ["WHIdNumber"] = Account(),
            ["IsChangeOfAddress"] = false,
            ["IsNoWageReported"] = false,
            ["DepositScheduleType"] = IsSemiWeekly ? RefuseSchedule() : ScheduleOf(twiceMonthly: null),
            ["TotalTaxWithheld"] = Line("1"),
            ["DepositsOrOverpayments"] = Line("2"),
            ["TotalCreditAmount"] = 0,
            ["BalanceDue"] = Line("4"),
            ["Penalty"] = Line("5"),
            ["Interest"] = Line("6"),
            ["TotalDue"] = Line("7"),
            ["TotalTaxLiability"] = Line("1"),
        };

        if (IsMonthly)
        {
            form["MonthlyDeposit"] = Monthly("Month{0}TaxLiability", month => Line($"Month.{month}"));
        }

        return form;
    }

    private JsonObject Minnesota()
    {
        RequireDays("3");

        var form = new JsonObject
        {
            ["FilingFrequency"] = Filing.Quarter == 0 ? "ANNUAL" : "QUARTERLY",
            ["WHIdNumber"] = Account(),
            ["IsNoWageReported"] = Detail.People.Count == 0,
            ["NumberOfEmployees"] = Count("2"),
            ["TotalGrossWages"] = Line("1"),
            ["TotalTaxWithheld"] = Line("3"),
            ["TotalTaxPaid"] = Line("4"),
            ["TotalWithheldDue"] = Line("5"),
            ["WithheldTaxLiability"] = new JsonArray([.. Detail.Days.Select(day => (JsonNode)new JsonObject { ["Date"] = Date(day.Day), ["Amount"] = Round(day.Amount) })]),
        };

        if (Line("5") < 0)
        {
            form["OverPaymentRecoveryType"] = Overpayment("CREDIT");
        }

        return form;
    }

    private JsonObject NorthCarolina()
    {
        RefuseOverpayment(Line("18") > 0);

        return new JsonObject
        {
            ["WHIdNum"] = Account(),
            ["TaxWHDetails"] = new JsonObject(_months.Select((month, index) => KeyValuePair.Create<string, JsonNode>(month, Line((index + 1).ToString(CultureInfo.InvariantCulture))))),
            ["TotTaxWH"] = Line("13"),
            ["TaxWH2"] = Line("14"),
            ["TaxWH1099"] = Line("15"),
            ["TotTaxWHRep"] = Line("16"),
            ["TotTaxRep"] = Line("17"),
            ["Overpayment"] = 0,
            ["TaxAdj"] = Line("19"),
            ["Interest"] = Line("20"),
            ["Penalty"] = new JsonObject { ["LateFilingPenalty"] = Line("21a"), ["LatePenPenalty"] = Line("21b"), ["TotPenalties"] = Line("21c") },
            ["Refund"] = 0,
            ["BalanceDue"] = Line("23"),
        };
    }

    private JsonObject Oklahoma()
        => new()
        {
            ["WHIdNum"] = Account(),
            ["IsFinalReturn"] = false,
            ["IsChangeOfAddr"] = false,
            ["NumOfEmp"] = Count("A"),
            ["TotWages"] = Line("B"),
            ["TotTaxWH"] = Line("C"),
            ["Interest"] = 0,
            ["Penalty"] = 0,
            ["BalanceDue"] = Line("C"),
        };

    private JsonObject Pennsylvania()
    {
        var form = new JsonObject
        {
            ["WHIdNum"] = Account(),
            // The periods of a semiweekly depositor are numbered in a way TaxBandits doesn't document.
            ["DepositSchTyp"] = IsSemiWeekly ? RefuseSchedule() : ScheduleOf(twiceMonthly: "SEMI_MONTHLY"),
            ["TotWages"] = Line("Compensation"),
            ["TotTaxWH"] = Line("WithholdingTax"),
            ["TotTaxPaid"] = Line("Deposits"),
            ["Overpayment"] = Math.Max(0, Line("Deposits") - Line("WithholdingTax")),
            ["BalanceDue"] = Line("Payment"),
            ["TotTaxLiab"] = Line("WithholdingTax"),
        };

        if (IsQuarterly)
        {
            return form;
        }

        RequireDays("WithholdingTax");

        if (IsMonthly)
        {
            form["MonthlyTaxLiab"] = Monthly("TotMonth{0}TaxLiab", OfMonth);
        }
        else
        {
            var halves = Monthly("Month{0}FHTaxLiab", month => Detail.Days.Where(day => MonthOf(day.Day) == month && day.Day.Day <= 15).Sum(day => day.Amount));

            Add(halves, Monthly("Month{0}SHTaxLiab", month => Detail.Days.Where(day => MonthOf(day.Day) == month && day.Day.Day > 15).Sum(day => day.Amount)));

            if (halves.Any(half => (decimal)half.Value <= 0))
            {
                Problems.Add(S["TaxBandits takes this form from an employer that deposits twice a month only when tax was withheld in each half of each month: file it on the state's own site."]);
            }

            form["SemiMonthlyTaxLiab"] = halves;
        }

        return form;
    }

    private JsonObject SouthCarolina()
    {
        Refuse("5", S["Line 5 has penalty and interest together, and TaxBandits asks for each: file it on the state's own site."]);

        return new JsonObject
        {
            ["IsChangeOfAddr"] = false,
            ["WHIdNum"] = Account(),
            ["TotTaxWH"] = Line("1"),
            ["TotTaxPaid"] = Line("2"),
            ["Refund"] = Line("3"),
            ["TotWHDue"] = Line("4"),
            ["Penalty"] = 0,
            ["Interest"] = 0,
            ["TotPenaltyInterest"] = 0,
            ["BalanceDue"] = Line("6"),
        };
    }

    private JsonObject SouthCarolinaYear()
    {
        var form = SouthCarolina();

        Add(form, new JsonObject
        {
            ["JanToMar"] = Line("7.1"),
            ["AprToJun"] = Line("7.2"),
            ["JulToSep"] = Line("7.3"),
            ["OctToDec"] = Line("7.4"),
            ["QtrTotTaxWH"] = Line("7"),
            ["FormW2TaxWH"] = Line("8"),
            ["FormW2GTaxWH"] = 0,
            ["Form1099TaxWH"] = 0,
            ["RepTotTaxWH"] = Line("8"),
            ["TotSCIncome"] = Line("9"),
            ["NumOfFormsSubmitted"] = Count("10"),
        });

        return form;
    }

    private JsonObject Virginia()
        => new()
        {
            ["WHIdNum"] = Account(),
            ["TotTaxWH"] = Line("1"),
            ["TaxAdj"] = Line("2"),
            ["IsOverpayment"] = Line("2") < 0,
            ["IsUnderpayment"] = Line("2") > 0,
            ["TotTaxAdj"] = Line("3"),
            ["Penalty"] = Line("4"),
            ["Interest"] = Line("5"),
            ["BalanceDue"] = Line("6"),
        };

    private JsonObject Vermont()
    {
        // The law lets employees pay a quarter of it, and TaxBandits takes only less than that.
        if (Line("9") != 0 && Line("9") >= Round(Line("8") / 4))
        {
            Problems.Add(S["The employees paid a quarter or more of the Child Care Contribution (line 9 of line 8), and TaxBandits takes only less than a quarter: file it on the state's own site."]);
        }

        return new JsonObject
        {
            ["WHIdNum"] = Account(),
            ["NumOfEmp"] = new JsonObject { ["NumofFullTimeEmp"] = Math.Max(0, Count("A") - Detail.PartTime), ["NumofPartTimeEmp"] = Math.Min(Count("A"), Detail.PartTime) },
            ["TotWages"] = Line("1"),
            ["TotTaxWH"] = Line("2"),
            ["NonWagePayment"] = Line("3"),
            ["NonWageTaxWH"] = Line("4"),
            ["TotPayment"] = Line("5"),
            ["IsNoChildCareContrib"] = Line("8") == 0,
            ["ChildCareWages"] = Line("7"),
            ["ContribDue"] = Line("8"),
            ["EmployeeChildCare"] = Line("9"),
            ["IsNoHealthCareContrib"] = Line("12") == 0,
            ["AdjFTE"] = Line("11"),
            ["TotHealthCareDue"] = Line("12"),
            ["TotWHDue"] = Line("13"),
            ["TotTaxPaid"] = Line("14"),
            ["Refund"] = Line("15"),
            ["BalanceDue"] = Line("16"),
        };
    }
}
