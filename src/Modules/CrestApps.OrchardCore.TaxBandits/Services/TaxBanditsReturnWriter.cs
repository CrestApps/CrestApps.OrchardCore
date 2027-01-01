using System.Globalization;
using System.Text.Json.Nodes;
using CrestApps.OrchardCore.Payroll.Core.UnitedStates;
using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.TaxBandits.Models;
using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.TaxBandits.Services;

/// <summary>
/// Writes the return of a payroll filing as the TaxBandits API 1.7.3 takes it. The PIN that signs it is left out: the
/// channel adds it on the way, so it is never kept with the submission.
/// </summary>
internal sealed class TaxBanditsReturnWriter
{
    private static readonly string[] _months = ["Jan", "Feb", "Mar", "Apr", "May", "Jun", "Jul", "Aug", "Sep", "Oct", "Nov", "Dec"];

    private readonly PayrollFiling _filing;
    private readonly IReadOnlyDictionary<string, string> _choices;
    private readonly IList<string> _problems;
    private readonly decimal? _withReturnBelow;

    internal readonly IStringLocalizer S;

    public TaxBanditsReturnWriter(PayrollFiling filing, IReadOnlyDictionary<string, string> choices, IList<string> problems, decimal? withReturnBelow, IStringLocalizer stringLocalizer)
    {
        _filing = filing;
        _choices = choices;
        _problems = problems;
        _withReturnBelow = withReturnBelow;
        S = stringLocalizer;
    }

    /// <summary>
    /// Writes the return.
    /// </summary>
    /// <param name="employer">The employer.</param>
    /// <param name="settings">What TaxBandits needs to know of it.</param>
    /// <returns>The body of the call that saves it.</returns>
    public JsonObject Write(Employer employer, TaxBanditsEmployerSettings settings)
    {
        var formName = TaxBanditsForms.NameOf(_filing.Form);
        var header = new JsonObject
        {
            ["ReturnType"] = formName.ToUpperInvariant(),
            ["TaxYr"] = _filing.Year.ToString(CultureInfo.InvariantCulture),
        };

        if (_filing.Quarter > 0)
        {
            header["Qtr"] = $"Q{_filing.Quarter}";
        }

        header["Business"] = Business(employer, settings);
        header["IsThirdPartyDesignee"] = false;
        header["ThirdPartyDesignee"] = null;
        header["SignatureDetails"] = new JsonObject
        {
            ["SignatureType"] = settings.SignatureMethod == TaxBanditsSignatureMethod.ReportingAgent ? "REPORTING_AGENT" : "ONLINE_SIGN_PIN",
            ["OnlineSignaturePIN"] = null,
            ["ReportingAgentPIN"] = null,
        };

        if (formName != "Form940")
        {
            header["BusinessStatusDetails"] = new JsonObject
            {
                ["IsBusinessClosed"] = false,
                ["BusinessClosedDetails"] = null,
                ["IsBusinessTransferred"] = false,
                ["BusinessTransferredDetails"] = null,
                ["IsSeasonalEmployer"] = false,
            };
        }

        return new JsonObject
        {
            [$"{formName}Records"] = new JsonArray(new JsonObject
            {
                ["SequenceId"] = "1",
                ["ReturnHeader"] = header,
                ["ReturnData"] = formName switch
                {
                    "Form940" => Form940(),
                    "Form941" => Form941(),
                    "Form943" => Form943(),
                    "Form944" => Form944(),
                    _ => Form945(),
                },
            }),
        };
    }

    private JsonObject Business(Employer employer, TaxBanditsEmployerSettings settings)
    {
        var ein = Digits(string.IsNullOrWhiteSpace(employer.TaxId)
            ? employer.Registrations.FirstOrDefault(registration => string.Equals(registration.Jurisdiction, UnitedStatesTaxForms.Jurisdiction, StringComparison.OrdinalIgnoreCase))?.AccountId
            : employer.TaxId);
        var phone = Digits(employer.ContactPhone);
        var address = employer.Address;
        var state = address?.Region?.Trim().ToUpperInvariant();

        state = state?.StartsWith("US-", StringComparison.Ordinal) == true ? state[3..] : state;

        // A number with the country's code.
        phone = phone.Length == 11 && phone[0] == '1' ? phone[1..] : phone;

        Require(ein.Length == 9, S["The employer's tax ID is not an employer identification number of nine digits."]);
        Require(phone.Length == 10, S["The employer's contact phone is not a United States number of ten digits."]);
        Require(!string.IsNullOrWhiteSpace(employer.ContactName), S["The employer has no contact name."]);
        Require(!string.IsNullOrWhiteSpace(employer.ContactEmail), S["The employer has no contact email."]);
        Require(!string.IsNullOrWhiteSpace(employer.SignatoryName), S["The employer has no name of the person who signs."]);
        Require(TaxBanditsBusinessTypes.Allows(settings.BusinessType, settings.SignerTitle), S["Choose the kind of business and the title of the person who signs on the employer's 'TaxBandits' card."]);
        Require(settings.StoredPin.IsSet, S["The employer has no signature PIN on its 'TaxBandits' card."]);
        Require(
            address is not null
                && (string.IsNullOrWhiteSpace(address.Country) || string.Equals(address.Country, UnitedStatesTaxForms.Jurisdiction, StringComparison.OrdinalIgnoreCase))
                && !string.IsNullOrWhiteSpace(address.AddressLine1) && !string.IsNullOrWhiteSpace(address.City) && state is { Length: 2 } && Digits(address.PostalCode).Length is 5 or 9,
            S["The employer's address is not a complete address in the United States, with a two-letter state and a ZIP code."]);

        var tradeName = !string.IsNullOrWhiteSpace(employer.LegalName) && !string.Equals(employer.LegalName.Trim(), employer.Name?.Trim(), StringComparison.OrdinalIgnoreCase) ? employer.Name : null;

        return new JsonObject
        {
            ["BusinessId"] = null,
            ["BusinessNm"] = Fit(employer.PrintedName, 75),
            ["TradeNm"] = Fit(tradeName, 75),
            // TaxBandits ties a reference to the first EIN it came with for good, so a corrected EIN would be refused.
            ["PayerRef"] = null,
            ["IsEIN"] = true,
            ["EINorSSN"] = ein,
            ["Email"] = Fit(employer.ContactEmail, 100),
            ["ContactNm"] = Fit(employer.ContactName, 27),
            ["Phone"] = phone,
            ["BusinessType"] = settings.BusinessType,
            ["SigningAuthority"] = new JsonObject
            {
                ["Name"] = Fit(employer.SignatoryName, 35),
                ["Phone"] = phone,
                ["BusinessMemberType"] = settings.SignerTitle,
            },
            ["IsBusinessTerminated"] = false,
            ["IsForeign"] = false,
            ["USAddress"] = new JsonObject
            {
                ["Address1"] = Fit(address?.AddressLine1, 46),
                ["Address2"] = Fit(address?.AddressLine2, 46),
                ["City"] = Fit(address?.City, 50),
                ["State"] = state,
                ["ZipCd"] = address?.PostalCode?.Trim(),
            },
            ["ForeignAddress"] = null,
        };
    }

    private JsonObject Form941()
    {
        var form = new JsonObject
        {
            ["EmployeeCnt"] = (int)Box("1"),
            ["WagesAmt"] = Box("2"),
            ["FedIncomeTaxWHAmt"] = Box("3"),
            ["WagesNotSubjToSSMedcrTaxInd"] = Box("5a") + Box("5b") + Box("5c") == 0,
            ["TaxOnUnreportedTips3121qAmt"] = 0m,
            ["TotalTaxBeforeAdjustmentAmt"] = Box("6"),
            ["CurrentQtrFractionsCentsAmt"] = Box("7"),
            ["CurrentQuarterSickPaymentAmt"] = Box("8"),
            ["CurrQtrTipGrpTermLifeInsAdjAmt"] = Box("9"),
            ["TotalTaxAfterAdjustmentAmt"] = Box("10"),
        };

        SocialSecurityAndMedicare(form, "5");
        Totals(form, "12", "13");

        return WithDeposits("Form941", form, "12", QuarterlyDeposits);
    }

    private JsonObject Form944()
    {
        var form = new JsonObject
        {
            ["WagesAmt"] = Box("1"),
            ["FedIncomeTaxWHAmt"] = Box("2"),
            ["WagesNotSubjToSSMedcrTaxInd"] = Box("4a") + Box("4b") + Box("4c") == 0,
            ["TotalTaxBeforeAdjustmentAmt"] = Box("5"),
            ["CurrYearAdjAmt"] = Box("6"),
            ["TotalTaxAfterAdjustmentAmt"] = Box("7"),
        };

        SocialSecurityAndMedicare(form, "4");
        Totals(form, "9", "10");

        return WithDeposits("Form944", form, "9", () => YearlyDeposits("Form945A", day => $"Day{day}", "TaxLiabilityTotalAmt"));
    }

    private JsonObject Form943()
    {
        var form = new JsonObject
        {
            ["IsAddDiffFromPriorYear"] = false,
            ["EmployeeCnt"] = (int)Box("1"),
            ["SocialSecurityTaxCashWagesAmt"] = Box("2"),
            ["SocialSecurityTaxAmt"] = Box("3"),
            ["MedicareTaxCashWagesAmt"] = Box("4"),
            ["TaxOnMedicareWagesAmt"] = Box("5"),
            ["AddnlMedicareTaxCashWagesAmt"] = Box("6"),
            ["TaxOnAddnlMedicareTaxWagesAmt"] = Box("7"),
            ["FedIncomeTaxWHAmt"] = Box("8"),
            ["TotalTaxBeforeAdjustmentAmt"] = Box("9"),
            ["CurrentYearAdjustmentAmt"] = Box("10"),
            ["TotalTaxAfterAdjustmentAmt"] = Box("11"),
        };

        Totals(form, "13", "14");

        return WithDeposits("Form943", form, "13", () => YearlyDeposits("Form943A", day => day.ToString(CultureInfo.InvariantCulture), "TotalTaxLiabilityWholeYearAmt"));
    }

    private JsonObject Form945()
    {
        var (due, overpaid) = TaxBanditsForms.BalanceOf(_filing);

        return WithDeposits("Form945", new JsonObject
        {
            ["IsAddDiffFromPriorYear"] = false,
            ["FedIncomeTaxWHAmt"] = Box("1"),
            ["BackUpWHAmt"] = Box("2"),
            ["TotTax"] = Box("3"),
            ["TotTaxDepositAmt"] = Box("4"),
            ["BalanceDueAmt"] = due,
            ["OverpaidAmt"] = overpaid,
            ["OverPaymentRecoveryType"] = Overpayment(),
        }, "3", () => YearlyDeposits("Form945A", day => day.ToString(CultureInfo.InvariantCulture), "TotalTaxLiabilityWholeYearAmt"));
    }

    private JsonObject Form940()
    {
        var states = _filing.Schedules.FirstOrDefault(schedule => schedule.Name == FutaCreditReductionSchedule.ScheduleName)?.Rows ?? [];
        var reductions = states.Where(row => row.Amounts.Count > 2 && row.Amounts[0].Length > 0).ToList();
        var state = states.Count == 1 ? StateCode(states[0].Label) : states.Count > 1 ? null : _choices.GetValueOrDefault(TaxBanditsOptions.UnemploymentState);
        var exempt = (_choices.GetValueOrDefault(TaxBanditsOptions.ExemptPayments) ?? string.Empty)
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

        Require(states.Count > 1 || TaxBanditsChoices.UnemploymentStates.Contains(state, StringComparer.Ordinal), S["Choose the state unemployment tax was paid to."]);
        Require(Box("4") == 0 || exempt.Any(TaxBanditsChoices.ExemptPayments.Contains), S["Line 4 has payments exempt from FUTA tax: choose what they were."]);

        var form = new JsonObject
        {
            ["OneStateCd"] = state,
            ["IsCreditReduction"] = reductions.Count > 0,
            ["IsSuccessorEmployer"] = false,
            ["IsPymtsMadeToEmployees"] = Box("3") > 0,
            ["IsBusinessClosed"] = false,
            ["IsMultiState"] = states.Count > 1,
            ["WagesAmt"] = Box("3"),
            ["ExemptWagesAmt"] = Box("4"),
            ["WagesOverLmtAmt"] = Box("5"),
            ["TotExemptWagesAmt"] = Box("6"),
            ["TotTaxableWagesAmt"] = Box("7"),
            ["FUTATaxBeforeAdjAmt"] = Box("8"),
            ["MaxCreditAmt"] = Box("9"),
            ["FUTAAdjAmt"] = Box("10"),
            ["TotCrdtRedAmt"] = Box("11"),
            ["FUTATaxAfterAdjAmt"] = Box("12"),
            ["TotDepositAmt"] = Box("13"),
            ["FirstQtrTaxLiabilityAmt"] = Box("16a"),
            ["secondQtrTaxLiabilityAmt"] = Box("16b"),
            ["ThirdQtrTaxLiabilityAmt"] = Box("16c"),
            ["FourthQtrTaxLiabilityAmt"] = Box("16d"),
            ["TotTaxLiabilityAmt"] = Box("17"),
        };

        foreach (var reason in TaxBanditsChoices.ExemptPayments)
        {
            form[reason] = Box("4") > 0 && exempt.Contains(reason, StringComparer.Ordinal);
        }

        form["BalanceDueAmt"] = TaxBanditsForms.BalanceOf(_filing).Due;
        form["OverPaidAmt"] = TaxBanditsForms.BalanceOf(_filing).Overpaid;
        form["OverPaymentRecoveryType"] = Overpayment();

        return new JsonObject
        {
            ["Form940"] = form,
            ["IRSPaymentType"] = Payment(),
            ["IRSPayment"] = null,
            ["FinalPayRoll"] = null,
            ["ScheduleA"] = states.Count == 0 ? null : new JsonArray([.. states.Select(row => (JsonNode)new JsonObject
            {
                ["StateCd"] = StateCode(row.Label),
                ["TotTaxableFUTAwagesAmt"] = Amount(row.Amounts, 0),
                ["CreditReductionRt"] = Amount(row.Amounts, 1),
                ["CreditReductionAmt"] = Amount(row.Amounts, 2),
            })]),
        };
    }

    // Lines 5a to 5e of Form 941 and 4a to 4e of Form 944.
    private void SocialSecurityAndMedicare(JsonObject form, string line)
    {
        form["SocialSecurityTaxCashWagesAmt_Col1"] = Box(line + "a");
        form["TaxableSocSecTipsAmt_Col1"] = Box(line + "b");
        form["TaxableMedicareWagesTipsAmt_Col1"] = Box(line + "c");
        form["TxblWageTipsSubjAddnlMedcrAmt_Col1"] = Box(line + "d");
        form["SocialSecurityTaxAmt_Col2"] = Box(line + "a.tax");
        form["TaxOnSocialSecurityTipsAmt_Col2"] = Box(line + "b.tax");
        form["TaxOnMedicareWagesTipsAmt_Col2"] = Box(line + "c.tax");
        form["TaxOnWageTipsSubjAddnlMedcrAmt_Col2"] = Box(line + "d.tax");
        form["TotSSMdcrTaxAmt"] = Box(line + "e");
    }

    private void Totals(JsonObject form, string total, string deposits)
    {
        var (due, overpaid) = TaxBanditsForms.BalanceOf(_filing);

        form["PayrollTaxCreditAmt"] = 0m;
        form["IsPayrollTaxCredit"] = false;
        form["Form8974"] = null;
        form["TotTaxAfterAdjustmentAndNonRfdCr"] = Box(total);
        form["TotTaxDepositAmt"] = Box(deposits);
        form["BalanceDueAmt"] = due;
        form["OverpaidAmt"] = overpaid;
        form["OverPaymentRecoveryType"] = Overpayment();
    }

    private JsonObject WithDeposits(string formName, JsonObject form, string total, Func<JsonObject> deposits)
    {
        var isSmall = Box(total) < _withReturnBelow;

        Require(isSmall || Liability().ByMonth.Values.Sum() == Box(total), S["The taxes owed by date don't add up to line {0}, and the Internal Revenue Service refuses a return where they differ.", total]);

        return new JsonObject
        {
            [formName] = form,
            ["IRSPaymentType"] = Payment(),
            ["IRSPayment"] = null,
            // The other forms say that the total is small; Form 945 is refused unless it says nothing.
            ["DepositScheduleType"] = !isSmall
                ? deposits()
                : formName == "Form945"
                    ? null
                    : new JsonObject { ["DepositorType"] = "MINTAXLIABILITY", ["MonthlyDepositor"] = null, ["SemiWeeklyDepositor"] = null },
        };
    }

    private JsonObject QuarterlyDeposits()
    {
        var (monthly, byDay, byMonth) = Liability();
        var first = ((_filing.Quarter - 1) * 3) + 1;
        var liability = new JsonObject();

        for (var index = 0; index < 3; index++)
        {
            if (monthly)
            {
                liability[$"TaxLiabilityMonth{index + 1}"] = byMonth.GetValueOrDefault(first + index);
            }
            else
            {
                liability[$"ScheduleBMonth{index + 1}Amt"] = Days(byDay, first + index, day => $"Day{day}");
            }
        }

        return Deposits(monthly, liability, "TotalQuarterTaxLiabilityAmt", byMonth);
    }

    private JsonObject YearlyDeposits(string record, Func<int, string> dayName, string totalName)
    {
        var (monthly, byDay, byMonth) = Liability();
        var liability = new JsonObject();

        for (var month = 1; month <= 12; month++)
        {
            if (monthly)
            {
                liability[$"{_months[month - 1]}TaxLiability"] = byMonth.GetValueOrDefault(month);
            }
            else
            {
                liability[$"{record}{_months[month - 1]}MonthAmt"] = Days(byDay, month, dayName);
                liability[$"{record}{_months[month - 1]}MonthTotAmt"] = byMonth.GetValueOrDefault(month);
            }
        }

        return Deposits(monthly, liability, totalName, byMonth);
    }

    private static JsonObject Deposits(bool monthly, JsonObject liability, string totalName, Dictionary<int, decimal> byMonth)
        => new()
        {
            ["DepositorType"] = monthly ? "MONTHLY" : "SEMIWEEKLY",
            ["MonthlyDepositor"] = monthly ? liability : null,
            ["SemiWeeklyDepositor"] = monthly ? null : liability,
            [totalName] = byMonth.Values.Sum(),
        };

    private static JsonArray Days(Dictionary<DateOnly, decimal> byDay, int month, Func<int, string> dayName)
        => byDay.Where(day => day.Key.Month == month).OrderBy(day => day.Key).ToList() is { Count: > 0 } days
            ? new JsonArray([.. days.Select(day => (JsonNode)new JsonObject { ["Day"] = dayName(day.Key.Day), ["Amt"] = day.Value })])
            : null;

    // When the taxes were owed, from the table of the filing.
    private (bool Monthly, Dictionary<DateOnly, decimal> ByDay, Dictionary<int, decimal> ByMonth) Liability()
    {
        var schedule = _filing.Schedules.FirstOrDefault(candidate => candidate.Name is FederalLiabilitySchedule.MonthlyName or "941-B" or "943-A" or "945-A");
        var rows = schedule?.Rows.Where(row => !string.IsNullOrEmpty(row.Key)).ToList() ?? [];

        // A filing prepared before the rows had their day.
        Require(rows.Count > 0, S["The filing doesn't say when the taxes were owed: prepare it again."]);

        if (schedule?.Name == FederalLiabilitySchedule.MonthlyName)
        {
            return (true, [], rows.ToDictionary(row => int.Parse(row.Key, CultureInfo.InvariantCulture), row => Amount(row.Amounts, 0)));
        }

        var byDay = rows
            .GroupBy(row => DateOnly.ParseExact(row.Key, "yyyy-MM-dd", CultureInfo.InvariantCulture))
            .ToDictionary(day => day.Key, day => day.Sum(row => Amount(row.Amounts, 0)));

        return (false, byDay, byDay.GroupBy(day => day.Key.Month).ToDictionary(month => month.Key, month => month.Sum(day => day.Value)));
    }

    private string Payment()
        => TaxBanditsForms.BalanceOf(_filing).Due <= 0
            ? null
            : _choices.GetValueOrDefault(TaxBanditsOptions.BalancePayment) == TaxBanditsChoices.Check ? TaxBanditsChoices.Check : TaxBanditsChoices.Eftps;

    private string Overpayment()
        => TaxBanditsForms.BalanceOf(_filing).Overpaid <= 0
            ? null
            : _choices.GetValueOrDefault(TaxBanditsOptions.Overpayment) == TaxBanditsChoices.Refund ? TaxBanditsChoices.Refund : TaxBanditsChoices.ApplyToNextReturn;

    private decimal Box(string number)
        => Math.Round(_filing.Boxes.GetValueOrDefault(number), 2, MidpointRounding.AwayFromZero);

    private void Require(bool met, LocalizedString problem)
    {
        if (!met && !_problems.Contains(problem.Value))
        {
            _problems.Add(problem.Value);
        }
    }

    private static decimal Amount(IList<string> amounts, int index)
        => index < amounts.Count && decimal.TryParse(amounts[index], NumberStyles.Number, CultureInfo.InvariantCulture, out var amount) ? amount : 0;

    private static string StateCode(string state)
        => state?.StartsWith("US-", StringComparison.OrdinalIgnoreCase) == true ? state[3..] : state;

    private static string Fit(string value, int length)
        => string.IsNullOrWhiteSpace(value) ? null : value.Trim() is var text && text.Length > length ? text[..length].TrimEnd() : text;

    private static string Digits(string value)
        => new([.. (value ?? string.Empty).Where(char.IsAsciiDigit)]);
}
