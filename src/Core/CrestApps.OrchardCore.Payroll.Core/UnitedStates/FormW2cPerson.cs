using CrestApps.OrchardCore.Payroll.Core.TaxForms;
using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.Taxation.Models;

namespace CrestApps.OrchardCore.Payroll.Core.UnitedStates;

/// <summary>
/// A person's Form W-2 or 1099-NEC as it was filed and as it should have been, for Form W-2c or a corrected Form 1099-NEC.
/// </summary>
/// <param name="Before">The statement filed, or <see langword="null"/> for someone who had none and needs an original form.</param>
/// <param name="Now">The correct one. Every amount is zero for someone reported by mistake.</param>
/// <param name="Subject">The statement that names the person.</param>
public sealed record FormW2cPerson(PayrollFilingPerson Before, PayrollFilingPerson Now, PayrollFilingPerson Subject)
{
    /// <summary>
    /// Gets a value indicating whether the tax id changes.
    /// </summary>
    public bool IsTaxIdChanged
        => Before is not null && !PayrollFilingTaxIds.AreSame(Before, Now);

    /// <summary>
    /// Gets a value indicating whether the name changes.
    /// </summary>
    public bool IsNameChanged
        => Before is not null && !string.Equals(Before.Name?.Trim(), Now.Name?.Trim(), StringComparison.Ordinal);

    /// <summary>
    /// Pairs the people of a filed form with those of the amended one.
    /// </summary>
    /// <param name="filed">The filing being corrected.</param>
    /// <param name="amended">The amended filing, with the correct amounts.</param>
    /// <returns>Everyone on either, changed or not.</returns>
    public static IReadOnlyList<FormW2cPerson> Pair(PayrollFiling filed, PayrollFiling amended)
    {
        ArgumentNullException.ThrowIfNull(filed);
        ArgumentNullException.ThrowIfNull(amended);

        var people = new List<FormW2cPerson>();
        var left = filed.People.ToList();

        foreach (var person in amended.People)
        {
            var before = left.FirstOrDefault(candidate => candidate.ProfileId == person.ProfileId && candidate.StaffMemberId == person.StaffMemberId && candidate.Jurisdiction == person.Jurisdiction);

            left.Remove(before);
            people.Add(new FormW2cPerson(before, person, person));
        }

        // Someone reported by mistake: every amount goes to zero.
        people.AddRange(left.Select(before => new FormW2cPerson(before, new PayrollFilingPerson { Name = before.Name, TaxIdHint = before.TaxIdHint, TaxIdHash = before.TaxIdHash }, before)));

        return people;
    }

    /// <summary>
    /// Lists the boxes of the person that change, state and local ones apart.
    /// </summary>
    /// <param name="form">The form.</param>
    /// <returns>The boxes, in the form's order.</returns>
    public IReadOnlyList<TaxFormField> ListBoxes(TaxForm form)
    {
        ArgumentNullException.ThrowIfNull(form);

        return Before is null
            ? []
            : [.. form.Fields.Where(field => field.Level == TaxFormFieldLevel.Recipient && field.Print != TaxFormFieldPrint.Never && IsChanged(field))];
    }

    /// <summary>
    /// Lists the state and local taxes of the person, changed or not.
    /// </summary>
    /// <returns>The places.</returns>
    public IReadOnlyList<FormW2cPlace> ListPlaces()
    {
        var before = ByPlace(Before?.JurisdictionAmounts, Now.JurisdictionAmounts);
        var now = ByPlace(Now.JurisdictionAmounts, Before?.JurisdictionAmounts);

        return [.. before.Keys.Concat(now.Keys).Distinct(StringComparer.OrdinalIgnoreCase).Select(place => new FormW2cPlace(place, before.GetValueOrDefault(place), now.GetValueOrDefault(place)))];
    }

    /// <summary>
    /// Gets a text of a statement.
    /// </summary>
    /// <param name="person">The statement.</param>
    /// <param name="field">The box.</param>
    /// <returns>The text, empty for none.</returns>
    public static string TextOf(PayrollFilingPerson person, TaxFormField field)
    {
        ArgumentNullException.ThrowIfNull(person);
        ArgumentNullException.ThrowIfNull(field);

        return (person.Codes ?? []).GetValueOrDefault(field.Number) ?? string.Empty;
    }

    private bool IsChanged(TaxFormField field)
        => field.IsText
            ? !string.Equals(TextOf(Before, field), TextOf(Now, field), StringComparison.Ordinal)
            : Before.Boxes.GetValueOrDefault(field.Number) != Now.Boxes.GetValueOrDefault(field.Number);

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
                group => new PayrollFilingJurisdictionAmount
                {
                    Jurisdiction = group.First().Jurisdiction,
                    Name = group.First().Name,
                    AccountId = group.Select(amount => amount.AccountId).FirstOrDefault(account => !string.IsNullOrWhiteSpace(account)),
                    Wages = group.Sum(amount => amount.Wages),
                    Tax = group.Sum(amount => amount.Tax),
                },
                StringComparer.OrdinalIgnoreCase);
    }
}
