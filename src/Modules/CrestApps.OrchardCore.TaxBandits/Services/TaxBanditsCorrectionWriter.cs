using System.Globalization;
using System.Text.Json.Nodes;
using CrestApps.OrchardCore.Payroll.Core.UnitedStates;
using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.TaxBandits.Models;
using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.TaxBandits.Services;

/// <summary>
/// Writes Form 941-X, the correction of a filed Form 941, as the TaxBandits API 1.7.3 takes it. Only the lines with a
/// correction are sent, as the form asks.
/// </summary>
internal sealed class TaxBanditsCorrectionWriter
{
    private static readonly Dictionary<string, string> _names = new(StringComparer.Ordinal)
    {
        ["6"] = "WagesAmt",
        ["7"] = "FedIncomeTaxWHAmt",
        ["8"] = "SocialSecurityTaxCashWagesAmt",
        ["11"] = "TaxableSocSecTipsAmt",
        ["12"] = "TaxableMedicareWagesTipsAmt",
        ["13"] = "TxblWageTipsSubjAddnlMedcrAmt",
        ["15"] = "TaxAdjustmentAmt",
    };

    private readonly PayrollFiling _filing;
    private readonly IReadOnlyList<Form941XLine> _lines;
    private readonly IReadOnlyDictionary<string, string> _choices;
    private readonly IList<string> _problems;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="TaxBanditsCorrectionWriter"/> class.
    /// </summary>
    /// <param name="filing">The amended filing.</param>
    /// <param name="lines">The lines it corrects, or <see langword="null"/> when they can't be worked out.</param>
    /// <param name="choices">The choices made when it is submitted.</param>
    /// <param name="problems">Gets what is missing.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public TaxBanditsCorrectionWriter(PayrollFiling filing, IReadOnlyList<Form941XLine> lines, IReadOnlyDictionary<string, string> choices, IList<string> problems, IStringLocalizer stringLocalizer)
    {
        _filing = filing;
        _lines = lines ?? [];
        _choices = choices;
        _problems = problems;
        S = stringLocalizer;

        if (lines is null)
        {
            problems.Add(S["The form this one corrects is not on record, so the corrections can't be worked out."]);
        }
        else if (lines.Count == 0)
        {
            problems.Add(S["Nothing differs from the filed form, so there is no Form 941-X to file."]);
        }
    }

    /// <summary>
    /// Writes the form.
    /// </summary>
    /// <param name="employer">The employer.</param>
    /// <param name="settings">What TaxBandits needs to know of it.</param>
    /// <returns>The body of the call that saves it.</returns>
    public JsonObject Write(Employer employer, TaxBanditsEmployerSettings settings)
    {
        var header = TaxBanditsReturnHeader.Write(TaxBanditsForms.Form941X, _filing, employer, settings, _problems, S);

        header["ErrorsDisDate"] = FoundOn();
        header["BusinessStatusDetails"] = new JsonObject { ["IsBusinessClosed"] = false };

        var total = _lines.Sum(line => line.Tax ?? 0);
        var isClaim = IsOverreported(_lines) && Choice(TaxBanditsOptions.OverpaidTax) == TaxBanditsChoices.Claim;
        var explanation = Choice(TaxBanditsOptions.Explanation);

        if (string.IsNullOrWhiteSpace(explanation))
        {
            _problems.Add(S["Explain what was wrong and how you found the right amounts (line 43)."]);
        }

        // Form 941's fractions of cents can go below zero, and TaxBandits takes no such amount here.
        if (_lines.Any(line => line.Now < 0 || line.Before < 0))
        {
            _problems.Add(S["TaxBandits takes no amount below zero on this form, which the tax adjustments (line 15) have: file it on the agency's own site."]);
        }

        var data = new JsonObject
        {
            ["Form941X"] = new JsonObject
            {
                ["TypeOfError"] = isClaim ? TaxBanditsChoices.Claim : TaxBanditsChoices.Adjust,
                ["Certifications"] = Certifications(total, isClaim),
                ["TotalCorrectionAmt"] = Column(line => line.Now),
                ["OriginallyReportedOrPrevCorrection"] = Column(line => line.Before),
                ["CorrectionReportedDifference"] = Column(line => line.Difference),
                ["TaxCorrection"] = Column(line => line.Tax),
                ["CombinedTaxAmt"] = total,
                ["TotalAmt"] = total,
                ["IsCorrectionUndrReportedOvrReporteddAmt"] = Choice(TaxBanditsOptions.NetsBoth) == bool.TrueString,
                ["IsCorrectionReclassWrks"] = false,
                ["CorrectionExpln"] = explanation?.Trim(),
            },
        };

        if (total > 0)
        {
            data["IRSPaymentType"] = Choice(TaxBanditsOptions.BalancePayment) == TaxBanditsChoices.Check ? TaxBanditsChoices.Check : TaxBanditsChoices.Eftps;
        }

        return new JsonObject
        {
            [$"{TaxBanditsForms.Form941X}Records"] = new JsonArray(new JsonObject
            {
                ["SequenceId"] = "1",
                ["ReturnHeader"] = header,
                ["ReturnData"] = data,
            }),
        };
    }

    /// <summary>
    /// Gets whether a correction lowers a tax, so the employees' share has to be accounted for.
    /// </summary>
    /// <param name="lines">The lines.</param>
    /// <returns><see langword="true"/> when one does.</returns>
    public static bool IsOverreported(IReadOnlyList<Form941XLine> lines)
        => lines?.Any(line => line.Tax < 0) == true;

    private JsonObject Certifications(decimal total, bool isClaim)
    {
        if (Choice(TaxBanditsOptions.WageStatementsFiled) != bool.TrueString)
        {
            _problems.Add(S["Confirm that the Forms W-2 or W-2c with the right amounts were filed or will be (line 3)."]);
        }

        var certifications = new JsonObject { ["Is3FiledW2W2c"] = true };

        foreach (var name in new[] { "Is4aRpdOrReimb", "Is4bAdjEmplShr", "Is4cAdjNotWth", "Is5aRpdReimb", "Is5bWrttnCnsnt", "Is5cClmEmplShr", "Is5dClmNotWth" })
        {
            certifications[name] = false;
        }

        if (!IsOverreported(_lines))
        {
            return certifications;
        }

        var raises = _lines.Any(line => line.Tax > 0);

        if (isClaim && raises)
        {
            _problems.Add(S["A claim for a refund can't raise another line of the form: choose the credit, or file the two corrections apart."]);
        }
        else if (total > 0)
        {
            _problems.Add(S["TaxBandits can't take a form that lowers one tax and has tax due in total: file the two corrections apart on the agency's own site."]);
        }

        var certification = (isClaim, Choice(TaxBanditsOptions.EmployeeShare)) switch
        {
            (false, TaxBanditsChoices.Repaid) => "Is4aRpdOrReimb",
            (false, TaxBanditsChoices.NotWithheld) => "Is4cAdjNotWth",
            (true, TaxBanditsChoices.Repaid) => "Is5aRpdReimb",
            (true, TaxBanditsChoices.Consent) => "Is5bWrttnCnsnt",
            (true, TaxBanditsChoices.NotWithheld) => "Is5dClmNotWth",
            _ => null,
        };

        if (certification is not null)
        {
            certifications[certification] = true;
        }
        else
        {
            _problems.Add(Choice(TaxBanditsOptions.EmployeeShare) == TaxBanditsChoices.Consent
                ? S["The employees' written consent is only for a claim. For a credit, repay them first."]
                : S["Choose what happened with the employees' share of the tax that was reported too high (lines 4 and 5)."]);
        }

        return certifications;
    }

    private string FoundOn()
    {
        var last = new DateOnly(_filing.Year, Math.Max(1, _filing.Quarter) * 3, 1).AddMonths(1).AddDays(-1);

        if (!DateOnly.TryParseExact(Choice(TaxBanditsOptions.FoundOn), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var found) || found < last)
        {
            _problems.Add(S["Enter the day the mistake was found, after the quarter ended on {0}.", last.ToString("d", CultureInfo.CurrentCulture)]);

            return null;
        }

        return found.ToString("MM/dd/yyyy", CultureInfo.InvariantCulture);
    }

    private JsonObject Column(Func<Form941XLine, decimal?> amount)
    {
        var column = new JsonObject();

        foreach (var line in _lines)
        {
            if (amount(line) is { } value)
            {
                column[_names[line.Line]] = Math.Round(value, 2, MidpointRounding.AwayFromZero);
            }
        }

        return column;
    }

    private string Choice(string name)
        => _choices.GetValueOrDefault(name);
}
