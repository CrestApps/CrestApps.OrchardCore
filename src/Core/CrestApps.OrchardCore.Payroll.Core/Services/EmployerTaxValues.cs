using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.Taxation.Core.Services;
using CrestApps.OrchardCore.Taxation.Models;
using CrestApps.OrchardCore.Taxation.Services;

namespace CrestApps.OrchardCore.Payroll.Core.Services;

/// <summary>
/// The values agencies assigned an employer for taxes (<see cref="Employer.TaxValues"/>): the ones in effect on a pay
/// date for Taxation, the rule each one is for, and the move of the rates registrations carried before.
/// </summary>
internal static class EmployerTaxValues
{
    /// <summary>
    /// Gets the employer's values in effect on a day, by tax code, for Taxation's request.
    /// </summary>
    /// <param name="employer">The employer.</param>
    /// <param name="day">The pay date.</param>
    /// <returns>The values.</returns>
    public static List<IncomeTaxPayerValue> On(Employer employer, DateOnly day)
        => [.. (employer?.TaxValues ?? [])
            .Where(value => !string.IsNullOrEmpty(value?.TaxCode))
            .Select(value => (value.TaxCode, Rate: value.RateOn(day)))
            .Where(pair => pair.Rate is not null)
            .Select(pair => new IncomeTaxPayerValue { TaxCode = pair.TaxCode, Value = pair.Rate.Value })];

    /// <summary>
    /// Gets the kind of value a tax code takes, from its latest rule that takes one, or <see langword="null"/> when no
    /// rule of that code takes a payer's value.
    /// </summary>
    /// <param name="rules">The income tax rules, every version.</param>
    /// <param name="taxCode">The tax code.</param>
    /// <returns>One of <see cref="IncomeTaxPayerValueKinds"/>, or <see langword="null"/>.</returns>
    public static string KindOf(IEnumerable<IncomeTaxRule> rules, string taxCode)
        => (rules ?? [])
            .Where(rule => string.Equals(rule.TaxCode, taxCode, StringComparison.OrdinalIgnoreCase) && IncomeTaxPayerValueKinds.Find(rule.PayerValue) is not null)
            .OrderByDescending(rule => rule.EffectiveFrom)
            .Select(rule => IncomeTaxPayerValueKinds.Find(rule.PayerValue))
            .FirstOrDefault();

    /// <summary>
    /// Moves the rates the employer's registrations carried before rates were kept by tax code onto the taxes whose
    /// rules read them then: every rule, of any year, that takes each payer's rate and whose collecting jurisdiction and
    /// category picked that registration. A rate no such rule read is dropped, since no calculation used it.
    /// </summary>
    /// <param name="employer">The employer.</param>
    /// <param name="rules">The income tax rules, every version.</param>
    /// <returns>What was moved and the jurisdictions of the registrations whose rates were dropped.</returns>
    public static LegacyRateMove MoveLegacyRates(Employer employer, IEnumerable<IncomeTaxRule> rules)
    {
        ArgumentNullException.ThrowIfNull(employer);

#pragma warning disable CS0618 // The legacy rates are read here only to move them.
        var registrations = employer.Registrations ?? [];

        if (!registrations.Any(registration => registration?.Rates is not null))
        {
            return LegacyRateMove.None;
        }

        var candidates = registrations
            .Select(registration => new IncomeTaxRegistration
            {
                Jurisdiction = registration?.Jurisdiction?.Trim().ToUpperInvariant(),
                AccountId = registration?.AccountId,
                Categories = [.. registration?.Categories ?? []],
            })
            .ToList();
        var rateRules = (rules ?? [])
            .Where(rule => rule.PayerValue == IncomeTaxPayerValueKinds.Rate && !string.IsNullOrWhiteSpace(rule.TaxCode))
            .ToList();
        var moved = 0;
        var dropped = new List<string>();

        employer.TaxValues ??= [];

        for (var index = 0; index < registrations.Count; index++)
        {
            var registration = registrations[index];

            if (registration?.Rates is not { } rates)
            {
                continue;
            }

            registration.Rates = null;

            if (rates.Count == 0)
            {
                continue;
            }

            var codes = rateRules
                .Where(rule => ReferenceEquals(IncomeTaxRulesProvider.RegistrationFor(rule, candidates), candidates[index]))
                .Select(rule => rule.TaxCode.Trim().ToUpperInvariant())
                .Distinct(StringComparer.Ordinal)
                .ToList();

            if (codes.Count == 0)
            {
                dropped.Add(candidates[index].Jurisdiction ?? string.Empty);

                continue;
            }

            foreach (var code in codes)
            {
                var value = employer.TaxValues.FirstOrDefault(candidate => string.Equals(candidate.TaxCode, code, StringComparison.OrdinalIgnoreCase));

                if (value is null)
                {
                    value = new EmployerTaxValue { TaxCode = code };
                    employer.TaxValues.Add(value);
                }

                value.Rates ??= [];

                foreach (var rate in rates.Where(rate => !value.Rates.Any(existing => existing.EffectiveFrom == rate.EffectiveFrom)))
                {
                    value.Rates.Add(new DatedRate { EffectiveFrom = rate.EffectiveFrom, Rate = rate.Rate });
                    moved++;
                }
            }
        }
#pragma warning restore CS0618

        return new LegacyRateMove(moved, dropped);
    }
}

/// <summary>
/// What moving a registration's rates to the employer's tax values did.
/// </summary>
/// <param name="Moved">How many dated rates were added to tax values.</param>
/// <param name="Dropped">The jurisdictions of the registrations whose rates no rule read.</param>
internal sealed record LegacyRateMove(int Moved, IReadOnlyList<string> Dropped)
{
    public static readonly LegacyRateMove None = new(0, []);

    public bool Changed
        => Moved > 0 || Dropped.Count > 0;
}
