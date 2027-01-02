using CrestApps.OrchardCore.Payroll.Core.UnitedStates;
using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.Taxation.Models;

namespace CrestApps.OrchardCore.TaxBandits.Models;

/// <summary>
/// What amended Forms 1099-NEC change for the Internal Revenue Service or for one state. A contractor it has no form of
/// needs an original one, which TaxBandits doesn't take in the same submission as corrections.
/// </summary>
/// <param name="Form">Form 1099-NEC, which has the boxes.</param>
/// <param name="State">The state's two letters, or <see langword="null"/> for the Internal Revenue Service.</param>
/// <param name="People">Everyone on the filed or the amended forms.</param>
public sealed record TaxBanditsContractorCorrections(TaxForm Form, string State, IReadOnlyList<FormW2cPerson> People)
{
    /// <summary>
    /// Gets the contractors with a form to correct.
    /// </summary>
    public IReadOnlyList<FormW2cPerson> Changed
        => [.. People.Where(person => WasReported(person) && IsChanged(person))];

    /// <summary>
    /// Gets the contractors who need an original form.
    /// </summary>
    public IReadOnlyList<FormW2cPerson> New
        => [.. People.Where(person => !WasReported(person) && (State is null || WagesOf(person.Now) != 0))];

    /// <summary>
    /// Gets a value indicating whether there is nothing to correct and someone to add, so original forms are sent.
    /// </summary>
    public bool IsOriginals
        => Changed.Count == 0 && New.Count > 0;

    /// <summary>
    /// Gets the forms that are sent.
    /// </summary>
    public IReadOnlyList<PayrollFilingPerson> Subjects
        => [.. (IsOriginals ? New : Changed).Select(person => person.Subject)];

    /// <summary>
    /// Gets what a contractor was paid for the state.
    /// </summary>
    /// <param name="person">The contractor's form, or <see langword="null"/>.</param>
    /// <returns>The amount.</returns>
    public decimal WagesOf(PayrollFilingPerson person)
        => TaxBanditsStateCopies.AmountsOf(person, State).Sum(amount => amount.Wages);

    /// <summary>
    /// Lists the states with something to correct or to add.
    /// </summary>
    /// <returns>The states' two letters, in order.</returns>
    public IReadOnlyList<string> ListStates()
        =>
        [
            .. People
                .SelectMany(person => person.ListPlaces())
                .Select(place => place.Known.Region?.ToUpperInvariant())
                .Where(region => region is { Length: 5 } && region.StartsWith("US-", StringComparison.Ordinal))
                .Select(region => region[3..])
                .Distinct(StringComparer.Ordinal)
                .Where(state => this with { State = state } is var changes && changes.Changed.Count + changes.New.Count > 0)
                .Order(StringComparer.Ordinal),
        ];

    private bool WasReported(FormW2cPerson person)
        => person.Before is not null && (State is null || WagesOf(person.Before) != 0);

    // The state's copy names the contractor too.
    private bool IsChanged(FormW2cPerson person)
        => person.IsTaxIdChanged
            || person.IsNameChanged
            || (State is null ? person.ListBoxes(Form).Count > 0 : WagesOf(person.Before) != WagesOf(person.Now));
}
