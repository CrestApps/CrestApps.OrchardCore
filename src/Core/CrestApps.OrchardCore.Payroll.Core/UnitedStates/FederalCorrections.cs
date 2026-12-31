using System.Globalization;
using CrestApps.OrchardCore.Payroll.Core.Services;
using CrestApps.OrchardCore.Payroll.Core.TaxForms;
using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.Payroll.Services;
using CrestApps.OrchardCore.Taxation.Core.TaxForms;
using CrestApps.OrchardCore.Taxation.Models;
using CrestApps.OrchardCore.Taxation.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.Payroll.Core.UnitedStates;

/// <summary>
/// What an amended filing changes, in the shape of the form that corrects it: a Form W-2c for each person with a change
/// and the totals of Form W-3c, or the lines of Form 941-X. An amended filing itself holds the correct amounts; these
/// tables put them beside the amounts reported before.
/// </summary>
public sealed class FederalCorrections : IPayrollFilingContributor
{
    /// <summary>The stored name of a person's Form W-2c.</summary>
    public const string W2c = "W-2c";

    /// <summary>The stored name of the totals of Form W-3c.</summary>
    public const string W3c = "W-3c";

    /// <summary>The stored name of the lines of Form 941-X.</summary>
    public const string Form941X = "941-X";

    // A zero is written so on a correction, because an empty box means nothing changes.
    private const string Zero = "-0-";

    // The box 12 codes the W-3 and the W-3c add up in box 12a.
    private static readonly HashSet<string> _deferredCompensation = new(["12D", "12E", "12F", "12G", "12H", "12S", "12Y", "12AA", "12BB", "12EE"], StringComparer.OrdinalIgnoreCase);

    // The boxes the W-3c has a total of, in its order.
    private static readonly string[] _totals = ["1", "2", "3", "4", "5", "6", "7", "8", "10", "11", "12a", "16", "17", "18", "19"];

    private readonly IPayrollFilingManager _filings;
    private readonly ITaxFormManager _forms;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="FederalCorrections"/> class.
    /// </summary>
    /// <param name="filings">The filings.</param>
    /// <param name="forms">The tax forms.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public FederalCorrections(IPayrollFilingManager filings, ITaxFormManager forms, IStringLocalizer<FederalCorrections> stringLocalizer)
    {
        _filings = filings;
        _forms = forms;
        S = stringLocalizer;
    }

    /// <inheritdoc />
    public async Task ContributeAsync(PayrollFilingContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        var filing = context.Filing;
        var isW2 = string.Equals(filing.Form, UnitedStatesTaxForms.FormW2, StringComparison.OrdinalIgnoreCase);

        if (string.IsNullOrEmpty(filing.AmendsId)
            || (!isW2 && !string.Equals(filing.Form, UnitedStatesTaxForms.Form941, StringComparison.OrdinalIgnoreCase))
            || await _filings.FindAmendedAsync(filing, cancellationToken) is not { } filed
            || await _forms.FindByNameAsync(filing.Form, cancellationToken) is not { } form)
        {
            return;
        }

        if (isW2)
        {
            CorrectStatements(form, filed, filing);
        }
        else
        {
            CorrectReturn(form, filed, filing);
        }
    }

    /// <summary>
    /// Adds the Forms W-2c of the people with a change and the totals of Form W-3c.
    /// </summary>
    /// <param name="form">Form W-2.</param>
    /// <param name="filed">The filing being corrected.</param>
    /// <param name="amended">The amended filing, with the correct amounts.</param>
    public void CorrectStatements(TaxForm form, PayrollFiling filed, PayrollFiling amended)
    {
        ArgumentNullException.ThrowIfNull(form);
        ArgumentNullException.ThrowIfNull(filed);
        ArgumentNullException.ThrowIfNull(amended);

        var totals = _totals.ToDictionary(box => box, _ => (Before: 0m, Now: 0m, Changed: false), StringComparer.Ordinal);
        var forms = new List<PayrollFilingSchedule>();
        var left = filed.People.ToList();

        foreach (var person in amended.People)
        {
            var before = left.FirstOrDefault(candidate => candidate.ProfileId == person.ProfileId && candidate.StaffMemberId == person.StaffMemberId && candidate.Jurisdiction == person.Jurisdiction);

            if (before is null)
            {
                amended.Notes.Add(S["{0} was not on the filed form: file an original Form W-2 for them, not a Form W-2c.", person.Name]);

                continue;
            }

            left.Remove(before);
            Compare(form, before, person, person, forms, totals);
        }

        // Someone reported by mistake: every amount goes to zero.
        foreach (var before in left)
        {
            Compare(form, before, new PayrollFilingPerson { Name = before.Name, TaxIdHint = before.TaxIdHint, TaxIdHash = before.TaxIdHash }, before, forms, totals);
        }

        foreach (var schedule in forms)
        {
            amended.Schedules.Add(schedule);
        }

        if (forms.Count == 0)
        {
            amended.Notes.Add(S["Nothing differs from the filed form, so there is no Form W-2c to file."]);

            return;
        }

        var changed = _totals.Where(box => totals[box].Changed).ToList();

        amended.Schedules.Add(new PayrollFilingSchedule
        {
            Name = W3c,
            Title = S["Form W-3c: totals of the Forms W-2c"],
            Note = S["Box d, the number of Forms W-2c: {0}. Enter a total only for a box a Form W-2c corrects.", forms.Count] + (changed.Any(box => totals[box].Now < totals[box].Before) ? " " + S["Some totals go down: say why under 'Explain decreases here'."] : string.Empty),
            RowTitle = S["Box"],
            Columns = [S["Previously reported"], S["Correct information"]],
            Rows = [.. changed.Select(box => new PayrollFilingScheduleRow { Label = TotalLabel(form, box), Amounts = [Money(totals[box].Before), Money(totals[box].Now)] })],
        });
    }

    /// <summary>
    /// Adds the lines of Form 941-X.
    /// </summary>
    /// <param name="form">Form 941.</param>
    /// <param name="filed">The filing being corrected.</param>
    /// <param name="amended">The amended filing, with the correct amounts.</param>
    public void CorrectReturn(TaxForm form, PayrollFiling filed, PayrollFiling amended)
    {
        ArgumentNullException.ThrowIfNull(form);
        ArgumentNullException.ThrowIfNull(filed);
        ArgumentNullException.ThrowIfNull(amended);

        decimal Rate(string name)
            => TaxFormFormulaContext.ValueFor(form, name, amended.Year) ?? 0;

        // Each line of Form 941-X, the line of Form 941 it corrects and what its difference is multiplied by.
        (string Line, string Label, string Of, decimal? Rate)[] lines =
        [
            ("6", S["6 Wages, tips, and other compensation"], "2", null),
            ("7", S["7 Federal income tax withheld"], "3", 1),
            ("8", S["8 Taxable social security wages"], "5a", Rate("SocialSecurityRate")),
            ("11", S["11 Taxable social security tips"], "5b", Rate("SocialSecurityRate")),
            ("12", S["12 Taxable Medicare wages and tips"], "5c", Rate("MedicareRate")),
            ("13", S["13 Taxable wages and tips subject to Additional Medicare Tax withholding"], "5d", Rate("AdditionalMedicareRate")),
            ("15", S["15 Tax adjustments (Form 941, lines 7 to 9)"], "7", 1),
        ];

        var rows = new List<PayrollFilingScheduleRow>();
        var total = 0m;

        foreach (var (_, label, of, rate) in lines)
        {
            var before = filed.Boxes.GetValueOrDefault(of);
            var now = amended.Boxes.GetValueOrDefault(of);

            if (before == now)
            {
                continue;
            }

            var correction = rate is { } factor ? Math.Round((now - before) * factor, 2, MidpointRounding.AwayFromZero) : (decimal?)null;

            total += correction ?? 0;
            rows.Add(new PayrollFilingScheduleRow { Label = label, Amounts = [Amount(now), Amount(before), Amount(now - before), correction is { } tax ? Amount(tax) : string.Empty] });
        }

        if (rows.Count == 0)
        {
            amended.Notes.Add(S["Nothing differs from the filed form, so there is no Form 941-X to file."]);

            return;
        }

        rows.Add(new PayrollFilingScheduleRow { Label = S["23 Total of the tax corrections"], Amounts = [string.Empty, string.Empty, string.Empty, Amount(total)] });
        rows.Add(new PayrollFilingScheduleRow { Label = S["27 Total"], Amounts = [string.Empty, string.Empty, string.Empty, Amount(total)] });
        amended.Schedules.Add(new PayrollFilingSchedule
        {
            Name = Form941X,
            Title = S["Form 941-X: what to correct"],
            Note = total >= 0
                ? S["Tax was underreported. File Form 941-X and pay by the due date of the return for the quarter in which the error was found: April 30, July 31, October 31 or January 31. Explain each correction on line 43. A line that nets an amount reported too low with one reported too high needs line 41 checked. The amounts are for both the employee's and the employer's share."]
                : S["Tax was overreported. File Form 941-X to apply it as a credit (line 1) or to claim it back (line 2), after repaying the employees their share or getting their consent as lines 4 and 5 ask. Explain each correction on line 43. A line that nets an amount reported too low with one reported too high needs line 41 checked. The amounts are for both the employee's and the employer's share."],
            RowTitle = S["Line"],
            Columns = [S["Correct amount"], S["Previously reported"], S["Difference"], S["Tax correction"]],
            Rows = rows,
        });
    }

    private void Compare(TaxForm form, PayrollFilingPerson before, PayrollFilingPerson now, PayrollFilingPerson subject, List<PayrollFilingSchedule> forms, Dictionary<string, (decimal Before, decimal Now, bool Changed)> totals)
    {
        var rows = new List<PayrollFilingScheduleRow>();

        // Boxes e to g: a name or number that was wrong, with or without an amount.
        if (!PayrollFilingTaxIds.AreSame(before, now))
        {
            rows.Add(Row(string.Equals(before.TaxIdHint, now.TaxIdHint, StringComparison.Ordinal) ? S["f Social security number, last digits (an earlier digit changed)"] : S["f Social security number, last digits"], before.TaxIdHint ?? string.Empty, now.TaxIdHint ?? string.Empty));
        }

        if (!string.Equals(before.Name?.Trim(), now.Name?.Trim(), StringComparison.Ordinal))
        {
            rows.Add(Row(S["g Employee's name"], before.Name ?? string.Empty, now.Name ?? string.Empty));
        }

        foreach (var field in form.Fields.Where(field => field.Level == TaxFormFieldLevel.Recipient && field.Print != TaxFormFieldPrint.Never))
        {
            var label = field.Label ?? field.Number;

            if (field.IsText)
            {
                var (was, isNow) = ((before.Codes ?? []).GetValueOrDefault(field.Number) ?? string.Empty, (now.Codes ?? []).GetValueOrDefault(field.Number) ?? string.Empty);

                if (!string.Equals(was, isNow, StringComparison.Ordinal))
                {
                    rows.Add(Row(label, was, isNow));
                }

                continue;
            }

            var (amount, correct) = (before.Boxes.GetValueOrDefault(field.Number), now.Boxes.GetValueOrDefault(field.Number));

            if (amount == correct)
            {
                continue;
            }

            rows.Add(Row(label, Money(amount), Money(correct)));
            Total(_deferredCompensation.Contains(field.Number) ? "12a" : field.Number, amount, correct);
        }

        var (placesBefore, placesNow) = (ByPlace(before.JurisdictionAmounts, now.JurisdictionAmounts), ByPlace(now.JurisdictionAmounts, before.JurisdictionAmounts));

        foreach (var place in placesBefore.Keys.Concat(placesNow.Keys).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            var was = placesBefore.GetValueOrDefault(place);
            var correct = placesNow.GetValueOrDefault(place);
            var known = correct ?? was;
            var name = known.IsLocal ? known.Name ?? place : place;

            if (was?.Wages != correct?.Wages)
            {
                rows.Add(Row(known.IsLocal ? S["18 Local wages, tips, etc.: {0}", name] : S["16 State wages, tips, etc.: {0}", name], Money(was?.Wages ?? 0), Money(correct?.Wages ?? 0)));
                Total(known.IsLocal ? "18" : "16", was?.Wages ?? 0, correct?.Wages ?? 0);
            }

            if (was?.Tax != correct?.Tax)
            {
                rows.Add(Row(known.IsLocal ? S["19 Local income tax: {0}", name] : S["17 State income tax: {0}", name], Money(was?.Tax ?? 0), Money(correct?.Tax ?? 0)));
                Total(known.IsLocal ? "19" : "17", was?.Tax ?? 0, correct?.Tax ?? 0);
            }
        }

        if (rows.Count == 0)
        {
            return;
        }

        forms.Add(new PayrollFilingSchedule
        {
            Name = W2c,
            Title = S["Form W-2c Corrected Wage and Tax Statement"],
            Subject = now.Name ?? before.Name,
            ProfileId = subject.ProfileId,
            StaffMemberId = subject.StaffMemberId,
            Note = S["Only what changes is listed: leave every other box empty."],
            RowTitle = S["Box"],
            Columns = [S["Previously reported"], S["Correct information"]],
            Rows = rows,
        });

        void Total(string box, decimal was, decimal isNow)
        {
            if (totals.TryGetValue(box, out var total))
            {
                totals[box] = (total.Before + was, total.Now + isNow, true);
            }
        }
    }

    // The state and local amounts by place. When either statement was made before the codes of places were kept, those
    // of a jurisdiction are one, so a code alone is no correction.
    private static Dictionary<string, PayrollFilingJurisdictionAmount> ByPlace(IEnumerable<PayrollFilingJurisdictionAmount> amounts, IEnumerable<PayrollFilingJurisdictionAmount> others)
    {
        var all = (amounts ?? []).ToList();
        var uncoded = all.Concat(others ?? []).Where(amount => amount.IsLocal && string.IsNullOrEmpty(amount.LocalCode)).Select(amount => amount.Jurisdiction).ToHashSet(StringComparer.OrdinalIgnoreCase);

        return all
            .GroupBy(amount => !amount.IsLocal || string.IsNullOrEmpty(amount.LocalCode) || uncoded.Contains(amount.Jurisdiction) ? amount.Jurisdiction : $"{amount.Jurisdiction} {amount.LocalCode}", StringComparer.OrdinalIgnoreCase)
            .ToDictionary(
                group => group.Key,
                group => new PayrollFilingJurisdictionAmount { Jurisdiction = group.First().Jurisdiction, Name = group.First().Name, Wages = group.Sum(amount => amount.Wages), Tax = group.Sum(amount => amount.Tax) },
                StringComparer.OrdinalIgnoreCase);
    }

    private string TotalLabel(TaxForm form, string box)
        => box == "12a"
            ? S["12a Deferred compensation"]
            : form.Fields.FirstOrDefault(field => string.Equals(field.Number, box, StringComparison.OrdinalIgnoreCase))?.Label ?? box;

    private static PayrollFilingScheduleRow Row(string label, string before, string now)
        => new() { Label = label, Amounts = [before, now] };

    private static string Money(decimal amount)
        => amount == 0 ? Zero : Amount(amount);

    private static string Amount(decimal amount)
        => amount.ToString("0.00", CultureInfo.InvariantCulture);
}
