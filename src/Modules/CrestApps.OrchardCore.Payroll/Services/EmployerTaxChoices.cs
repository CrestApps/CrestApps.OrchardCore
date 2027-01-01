using System.Globalization;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Payroll.Core.Services;
using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.Payroll.ViewModels;
using CrestApps.OrchardCore.Taxation.Models;
using CrestApps.OrchardCore.Taxation.Services;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Options;
using OrchardCore.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Payroll.Services;

/// <summary>
/// What an employer's tax cards offer: the jurisdictions, taxes, programs and schedules to choose from, and the taxes
/// that take a rate of the employer's own.
/// </summary>
internal sealed class EmployerTaxChoices
{
    private readonly INamedCatalog<TaxJurisdiction> _jurisdictions;
    private readonly IIncomeTaxRuleManager _incomeTaxRules;
    private readonly IncomeTaxCategoryOptions _categories;
    private readonly IIncomeTaxCoverageManager _coverage;
    private readonly DepositScheduleNames _scheduleNames;
    private readonly IEnumerable<IMerchantTaxRegistrationStore> _salesTaxRegistrations;
    private readonly IEnumerable<IEmployerTaxValueProvider> _taxValueProviders;
    private readonly IStringLocalizerFactory _localizerFactory;
    private readonly IClock _clock;
    private IReadOnlyList<IncomeTaxRule> _rules;
    private IReadOnlyList<IncomeTaxCoverage> _expected;

    public EmployerTaxChoices(
        INamedCatalog<TaxJurisdiction> jurisdictions,
        IIncomeTaxRuleManager incomeTaxRules,
        IOptions<IncomeTaxCategoryOptions> categories,
        IIncomeTaxCoverageManager coverage,
        DepositScheduleNames scheduleNames,
        IEnumerable<IMerchantTaxRegistrationStore> salesTaxRegistrations,
        IEnumerable<IEmployerTaxValueProvider> taxValueProviders,
        IStringLocalizerFactory localizerFactory,
        IClock clock)
    {
        _jurisdictions = jurisdictions;
        _incomeTaxRules = incomeTaxRules;
        _categories = categories.Value;
        _coverage = coverage;
        _scheduleNames = scheduleNames;
        _salesTaxRegistrations = salesTaxRegistrations;
        _taxValueProviders = taxValueProviders;
        _localizerFactory = localizerFactory;
        _clock = clock;
    }

    /// <summary>
    /// Lists Taxation's income tax rules, every version.
    /// </summary>
    /// <returns>The rules.</returns>
    public async Task<IReadOnlyList<IncomeTaxRule>> RulesAsync()
        => _rules ??= [.. await _incomeTaxRules.ListAsync()];

    private async Task<IReadOnlyList<IncomeTaxCoverage>> ExpectedAsync()
        => _expected ??= await _coverage.ListAsync();

    /// <summary>
    /// The jurisdictions to choose from, by code: the tax jurisdictions set up under Taxation (named), the jurisdictions
    /// the income tax rules are for (a country pack's, such as US-MI or CA-QC) and any the employer already has.
    /// </summary>
    public async Task<IList<SelectListItem>> JurisdictionsAsync(Employer employer)
    {
        var names = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        foreach (var jurisdiction in await _jurisdictions.GetAllAsync())
        {
            if (!string.IsNullOrWhiteSpace(jurisdiction.Code))
            {
                names.TryAdd(jurisdiction.Code.Trim().ToUpperInvariant(), jurisdiction.Name);
            }
        }

        foreach (var rule in await RulesAsync())
        {
            foreach (var code in new[] { rule.Jurisdiction, rule.CollectedBy })
            {
                if (!string.IsNullOrWhiteSpace(code))
                {
                    names.TryAdd(code.Trim().ToUpperInvariant(), null);
                }
            }
        }

        foreach (var code in employer.Registrations.Select(registration => registration.Jurisdiction)
            .Concat(employer.WorkJurisdictions ?? [])
            .Concat((employer.TaxExceptions ?? []).Select(exception => exception.Jurisdiction))
            .Concat((await ExpectedAsync()).Select(tax => tax.Jurisdiction)))
        {
            if (!string.IsNullOrWhiteSpace(code))
            {
                names.TryAdd(code.Trim().ToUpperInvariant(), null);
            }
        }

        // By code, so a country is followed by its states and their cities (US, US-MI, US-MI-DETROIT).
        return [.. names
            .OrderBy(entry => entry.Key, StringComparer.Ordinal)
            .Select(entry => new SelectListItem(string.IsNullOrWhiteSpace(entry.Value) || string.Equals(entry.Value, entry.Key, StringComparison.OrdinalIgnoreCase) ? entry.Key : $"{entry.Key} ({entry.Value})", entry.Key))];
    }

    /// <summary>
    /// Lists the programs a private plan can stand in for.
    /// </summary>
    /// <returns>The choices.</returns>
    public async Task<IList<SelectListItem>> ProgramsAsync()
        => [.. (await RulesAsync())
            .Where(rule => !string.IsNullOrWhiteSpace(rule.Program) && rule.MonthlyAmount is null && rule.WeeklyAmount is null)
            .GroupBy(rule => rule.Program.Trim(), StringComparer.OrdinalIgnoreCase)
            .OrderBy(group => group.Key, StringComparer.Ordinal)
            .Select(group => new SelectListItem(group.OrderByDescending(rule => rule.EffectiveFrom).First().Name, group.Key))];

    /// <summary>
    /// Lists the codes of the taxes the site has rules for or is expected to have.
    /// </summary>
    /// <returns>The codes.</returns>
    public async Task<IList<string>> TaxCodesAsync()
        => [.. (await RulesAsync())
            .Select(rule => rule.TaxCode)
            .Concat((await ExpectedAsync()).Select(tax => tax.TaxCode))
            .Where(code => !string.IsNullOrWhiteSpace(code))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Order(StringComparer.Ordinal)];

    /// <summary>
    /// Lists the deposit schedules.
    /// </summary>
    /// <param name="employer">The employer.</param>
    /// <returns>The choices.</returns>
    public List<SelectListItem> DepositSchedules(Employer employer)
    {
        var options = _scheduleNames.Options();

        // A schedule saved by a recipe that isn't one of these stays choosable.
        foreach (var frequency in employer.Registrations.Select(registration => registration.DepositFrequency))
        {
            if (!string.IsNullOrWhiteSpace(frequency) && !options.Any(option => string.Equals(option.Value, frequency, StringComparison.OrdinalIgnoreCase)))
            {
                options.Add(new SelectListItem(frequency, frequency));
            }
        }

        return options;
    }

    /// <summary>
    /// Lists the registrations of a state: a combined return is a state's.
    /// </summary>
    /// <param name="employer">The employer.</param>
    /// <returns>The choices.</returns>
    public async Task<List<SelectListItem>> CombinedReturnsAsync(Employer employer)
    {
        var used = employer.Registrations.Select(registration => registration.CombinedReturnRegistrationId).Where(id => !string.IsNullOrEmpty(id)).ToHashSet(StringComparer.Ordinal);
        var options = new List<SelectListItem>();
        var states = (await _jurisdictions.GetAllAsync()).Where(jurisdiction => jurisdiction.Level == JurisdictionLevel.State).Select(jurisdiction => jurisdiction.ItemId).ToHashSet(StringComparer.Ordinal);

        foreach (var store in _salesTaxRegistrations)
        {
            options.AddRange((await store.GetAllAsync())
                .Where(registration => used.Contains(registration.ItemId) || (registration.IsActive && !string.IsNullOrEmpty(registration.JurisdictionId) && states.Contains(registration.JurisdictionId)))
                .OrderBy(registration => registration.Name, StringComparer.CurrentCultureIgnoreCase)
                .Select(registration => new SelectListItem(string.IsNullOrEmpty(registration.Name) ? registration.JurisdictionId : registration.Name, registration.ItemId)));
        }

        // A link to a registration that is gone is shown too, so saving something else never drops it without a word.
        options.AddRange(used.Where(id => !options.Any(option => option.Value == id)).Select(id => new SelectListItem(id, id)));

        return options;
    }

    /// <summary>
    /// Lists the tax categories a registration covers.
    /// </summary>
    /// <param name="employer">The employer.</param>
    /// <returns>The choices.</returns>
    public List<SelectListItem> Categories(Employer employer)
    {
        var options = _categories.Categories
            .Select(category => new SelectListItem(_localizerFactory.Localize(category.DisplayName).Value, category.Name))
            .ToList();

        // A registration covering several categories keeps them as one choice.
        foreach (var categories in employer.Registrations.Select(registration => string.Join(", ", registration.Categories ?? [])))
        {
            if (!string.IsNullOrEmpty(categories) && !options.Any(option => string.Equals(option.Value, categories, StringComparison.OrdinalIgnoreCase)))
            {
                options.Add(new SelectListItem(categories, categories));
            }
        }

        return options;
    }

    /// <summary>
    /// The taxes the Assigned Rates card shows: the income tax rules that take each payer's own value and are collected by
    /// one of the employer's registered jurisdictions, in effect today or later, and every tax the employer has values for
    /// (marked unused when no rule takes one any more). A tax code's latest rule names it and gives its default.
    /// </summary>
    public async Task<IList<EmployerTaxValueEditor>> TaxValueEditorsAsync(Employer employer)
    {
        var today = DateOnly.FromDateTime(_clock.UtcNow);
        var registered = (employer.Registrations ?? [])
            .Select(registration => registration.Jurisdiction?.Trim().ToUpperInvariant())
            .Where(jurisdiction => !string.IsNullOrEmpty(jurisdiction))
            .ToHashSet(StringComparer.Ordinal);
        var rules = (await RulesAsync())
            .Where(rule => IncomeTaxPayerValueKinds.Find(rule.PayerValue) is not null && !string.IsNullOrWhiteSpace(rule.TaxCode))
            .GroupBy(rule => rule.TaxCode.Trim().ToUpperInvariant())
            .ToDictionary(group => group.Key, group => group.OrderByDescending(rule => rule.EffectiveFrom).ToList(), StringComparer.Ordinal);
        var saved = (employer.TaxValues ?? [])
            .Where(value => !string.IsNullOrWhiteSpace(value.TaxCode))
            .GroupBy(value => value.TaxCode.Trim().ToUpperInvariant())
            .ToDictionary(group => group.Key, group => group.SelectMany(value => value.Rates ?? []).OrderBy(rate => rate.EffectiveFrom).ToList(), StringComparer.Ordinal);
        var codes = rules
            .Where(pair => pair.Value.Any(rule => rule.Enabled
                && (rule.EffectiveTo is null || rule.EffectiveTo >= today)
                && registered.Contains((rule.CollectedBy ?? rule.Jurisdiction)?.Trim().ToUpperInvariant() ?? string.Empty)))
            .Select(pair => pair.Key)
            .Concat(saved.Keys)
            .Distinct(StringComparer.Ordinal);
        var editors = new List<EmployerTaxValueEditor>();

        // What a country pack works out for a tax without a rate here, such as a levy entered on the Canada card.
        var worked = _taxValueProviders
            .SelectMany(provider => provider.List(employer, today))
            .GroupBy(value => value.TaxCode, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(group => group.Key, group => (decimal?)group.First().Value, StringComparer.OrdinalIgnoreCase);

        foreach (var code in codes)
        {
            var rule = rules.GetValueOrDefault(code)?.FirstOrDefault();
            var kind = IncomeTaxPayerValueKinds.Find(rule?.PayerValue);
            var rows = saved.GetValueOrDefault(code) ?? [];

            editors.Add(new EmployerTaxValueEditor(
                code,
                string.IsNullOrWhiteSpace(rule?.Name) ? code : rule.Name,
                kind,
                kind switch
                {
                    IncomeTaxPayerValueKinds.Multiplier => rule.ShareMultiplier,
                    IncomeTaxPayerValueKinds.HourlyAmount => rule.HourlyAmount,
                    IncomeTaxPayerValueKinds.PaidShare => 0m,
                    _ => worked.GetValueOrDefault(code) ?? rule?.Rate,
                },
                [.. rows.Select(rate => new EmployerTaxValueRow
                {
                    TaxCode = code,
                    Rate = rate.Rate.ToString("0.####", CultureInfo.InvariantCulture),
                    From = rate.EffectiveFrom == default ? null : rate.EffectiveFrom,
                })],
                rule?.NewPayerValue));
        }

        return [.. editors.OrderBy(editor => editor.IsUnused).ThenBy(editor => editor.Name, StringComparer.CurrentCultureIgnoreCase)];
    }
}
