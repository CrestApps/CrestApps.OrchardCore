using System.Globalization;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Addresses.Core.Editing;
using CrestApps.OrchardCore.Payroll.Core.Services;
using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.Payroll.Services;
using CrestApps.OrchardCore.Payroll.ViewModels;
using CrestApps.OrchardCore.Taxation.Models;
using CrestApps.OrchardCore.Taxation.Services;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Options;
using OrchardCore;
using OrchardCore.DisplayManagement;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Shapes;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Localization;
using OrchardCore.Modules;
using OrchardCore.Mvc.ModelBinding;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.Payroll.Drivers;

/// <summary>
/// The rows of the employer list and the employer editor: details, contact, tax registrations, the rates agencies
/// assigned for taxes and the address. The
/// company's own payroll edits the company with it, as "Company" and with no "Runs payroll" switch; Multiple Employers
/// edits every employer.
/// </summary>
internal sealed class EmployerDisplayDriver : DisplayDriver<Employer>
{
    private static readonly LocalizationSource _employerSource = LocalizationSource.Create<EmployerDisplayDriver>("Employer");
    private static readonly LocalizationSource _companySource = LocalizationSource.Create<EmployerDisplayDriver>("Company");

    private static readonly LocalizationSource _signatoryAndContactSource = LocalizationSource.Create<EmployerDisplayDriver>("Signatory and contact");
    private static readonly LocalizationSource _taxRegistrationsSource = LocalizationSource.Create<EmployerDisplayDriver>("Tax registrations");
    private static readonly LocalizationSource _taxExceptionsSource = LocalizationSource.Create<EmployerDisplayDriver>("Taxes calculated elsewhere");
    private static readonly LocalizationSource _sizeAndPlansSource = LocalizationSource.Create<EmployerDisplayDriver>("Employer size and private plans");
    private static readonly LocalizationSource _assignedRatesSource = LocalizationSource.Create<EmployerDisplayDriver>("Assigned rates");
    private static readonly LocalizationSource _addressSource = LocalizationSource.Create<EmployerDisplayDriver>("Address");

    private readonly IAddressEditorService _addressEditor;
    private readonly IShapeFactory _shapeFactory;
    private readonly ISiteService _siteService;
    private readonly INamedCatalog<TaxJurisdiction> _jurisdictions;
    private readonly IIncomeTaxRuleManager _incomeTaxRules;
    private readonly IncomeTaxCategoryOptions _categories;
    private readonly IStringLocalizerFactory _localizerFactory;
    private readonly IClock _clock;
    private readonly ILocalClock _localClock;
    private readonly IncomeTaxCoverageOptions _coverage;
    private readonly bool _multipleEmployers;
    private readonly IEnumerable<IEmployerTaxValueProvider> _taxValueProviders;
    private readonly DepositScheduleNames _scheduleNames;
    private readonly IEnumerable<IMerchantTaxRegistrationStore> _salesTaxRegistrations;
    private IReadOnlyList<IncomeTaxRule> _rules;

    internal readonly IStringLocalizer S;

    public EmployerDisplayDriver(
        IAddressEditorService addressEditor,
        IShapeFactory shapeFactory,
        ISiteService siteService,
        INamedCatalog<TaxJurisdiction> jurisdictions,
        IIncomeTaxRuleManager incomeTaxRules,
        IOptions<IncomeTaxCategoryOptions> categories,
        IStringLocalizerFactory localizerFactory,
        IClock clock,
        IOptions<PayrollEmployerOptions> employerOptions,
        IOptions<IncomeTaxCoverageOptions> coverage,
        ILocalClock localClock,
        DepositScheduleNames scheduleNames,
        IEnumerable<IMerchantTaxRegistrationStore> salesTaxRegistrations,
        IStringLocalizer<EmployerDisplayDriver> stringLocalizer,
        IEnumerable<IEmployerTaxValueProvider> taxValueProviders = null)
    {
        _taxValueProviders = taxValueProviders ?? [];
        _coverage = coverage?.Value ?? new IncomeTaxCoverageOptions();
        _localClock = localClock;
        _multipleEmployers = employerOptions?.Value.MultipleEmployers ?? false;
        _addressEditor = addressEditor;
        _shapeFactory = shapeFactory;
        _siteService = siteService;
        _jurisdictions = jurisdictions;
        _incomeTaxRules = incomeTaxRules;
        _categories = categories?.Value ?? new IncomeTaxCategoryOptions();
        _localizerFactory = localizerFactory;
        _clock = clock;
        _scheduleNames = scheduleNames;
        _salesTaxRegistrations = salesTaxRegistrations;
        S = stringLocalizer;
    }

    public override Task<IDisplayResult> DisplayAsync(Employer employer, BuildDisplayContext context)
    {
        if (context.DisplayType is not (OrchardCoreConstants.DisplayType.SummaryAdmin or OrchardCoreConstants.DisplayType.SummaryAdminGrid))
        {
            return Task.FromResult<IDisplayResult>(null);
        }

        if (context.Shape is Shape rowShape)
        {
            rowShape.Classes.Add("item");
            rowShape.Attributes["data-filter-value"] = $"{employer.Name} {employer.LegalName}".ToLowerInvariant();
        }

        return CombineAsync(
            View("Employer_Fields_SummaryAdmin", employer)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Content:1")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Name:1"),
            View("Employer_Tags_SummaryAdmin", employer)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Tags:5")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Details:5"),
            View("Employer_Buttons_SummaryAdmin", employer).Location("Actions:5"),
            View("Employer_ActionsMenu_SummaryAdmin", employer).Location("ActionsMenu:10"));
    }

    public override async Task<IDisplayResult> EditAsync(Employer employer, BuildEditorContext context)
    {
        if (context.IsNew && string.IsNullOrEmpty(employer.Currency))
        {
            var settings = await _siteService.GetSettingsAsync<PayrollSettings>();

            employer.Currency ??= settings.DefaultCurrency;
            employer.CountryPack ??= settings.DefaultCountryPack;
        }

        // An employer stored before rates were kept by tax code shows them on their taxes.
        EmployerTaxValues.MoveLegacyRates(employer, await RulesAsync());

        return Combine(
            Details(employer),
            await AddressAsync(await _addressEditor.BuildAsync(employer.Address, AddressOptions(employer.Address?.Country))));
    }

    public override async Task<IDisplayResult> UpdateAsync(Employer employer, UpdateEditorContext context)
    {
        var model = new EmployerViewModel();

        await context.Updater.TryUpdateModelAsync(model, Prefix);

        // The card shows an older employer's registration rates on their taxes, and posts them back as such.
        EmployerTaxValues.MoveLegacyRates(employer, await RulesAsync());

        employer.Name = model.Name;
        employer.LegalName = model.LegalName;
        employer.TaxId = model.TaxId;
        employer.CountryPack = model.CountryPack;
        employer.Currency = model.Currency;
        employer.LogoPath = string.IsNullOrWhiteSpace(model.LogoPath) ? null : model.LogoPath.Trim();
        employer.SignatoryName = model.SignatoryName;
        employer.SignatoryTitle = model.SignatoryTitle;
        employer.ContactName = model.ContactName;
        employer.ContactEmail = model.ContactEmail;
        employer.ContactPhone = model.ContactPhone;
        // The company always runs payroll; only Multiple Employers shows the switch.
        if (_multipleEmployers)
        {
            employer.Status = model.Active ? EmployerStatus.Active : EmployerStatus.Inactive;
        }
        employer.Registrations = ReadRegistrations(model.Registrations);
        employer.TaxValues = ReadTaxValues(model.TaxValueRows, context);
        employer.TaxExceptions = ReadTaxExceptions(model.TaxExceptions, employer.TaxExceptions);
        employer.Headcounts = ReadHeadcounts(model.Headcounts);
        employer.PrivatePlans = ReadPrivatePlans(model.PrivatePlans);
        employer.WorkJurisdictions = [.. (model.WorkJurisdictions ?? [])
            .Where(jurisdiction => !string.IsNullOrWhiteSpace(jurisdiction))
            .Select(jurisdiction => jurisdiction.Trim().ToUpperInvariant())
            .Distinct(StringComparer.Ordinal)];

        var address = new EmployerAddressViewModel();

        await context.Updater.TryUpdateModelAsync(address, Prefix + "Address");

        address.Address ??= new AddressEditorViewModel();

        if (!address.Address.HasAnyValue())
        {
            employer.Address = null;
        }
        else
        {
            var result = await _addressEditor.ValidateAsync(address.Address, context.Updater.ModelState, $"{Prefix}Address.{nameof(address.Address)}", AddressOptions(address.Address.Country));

            if (result.IsValid)
            {
                employer.Address = result.Address;
            }
        }

        await _addressEditor.PopulateAsync(address.Address, AddressOptions(address.Address.Country));

        return Combine(Details(employer), await AddressAsync(address.Address));
    }

    /// <summary>
    /// Reads the registration rows, one registration each; a row repeating another's jurisdiction, agency and account
    /// is the same registration.
    /// </summary>
    /// <param name="rows">The rows.</param>
    /// <returns>The registrations.</returns>
    internal static IList<EmployerTaxRegistration> ReadRegistrations(IEnumerable<EmployerRegistrationRow> rows)
    {
        var registrations = new List<EmployerTaxRegistration>();

        foreach (var row in rows ?? [])
        {
            if (row is null || (string.IsNullOrWhiteSpace(row.Jurisdiction) && string.IsNullOrWhiteSpace(row.Agency) && string.IsNullOrWhiteSpace(row.AccountId)))
            {
                continue;
            }

            var jurisdiction = row.Jurisdiction?.Trim().ToUpperInvariant();
            var registration = registrations.FirstOrDefault(item => item.Jurisdiction == jurisdiction && item.Agency == row.Agency?.Trim() && item.AccountId == row.AccountId?.Trim());

            if (registration is null)
            {
                registration = new EmployerTaxRegistration
                {
                    Jurisdiction = jurisdiction,
                    Agency = row.Agency?.Trim(),
                    AccountId = row.AccountId?.Trim(),
                    DepositFrequency = string.IsNullOrWhiteSpace(row.DepositFrequency) ? null : row.DepositFrequency.Trim(),
                    Categories = [.. (row.Categories ?? string.Empty).Split([',', ' ', ';'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)],
                    CombinedReturnRegistrationId = string.IsNullOrWhiteSpace(row.CombinedReturnRegistrationId) ? null : row.CombinedReturnRegistrationId.Trim(),
                };
                registrations.Add(registration);
            }
        }

        return registrations;
    }

    /// <summary>
    /// Reads the assigned rate rows into one entry per tax with its dated values; a tax whose rows were all removed has
    /// none. A value is typed with a dot for decimals.
    /// </summary>
    /// <param name="rows">The rows.</param>
    /// <param name="context">The editor context, for errors; or <see langword="null"/>.</param>
    /// <returns>The values by tax code.</returns>
    internal IList<EmployerTaxValue> ReadTaxValues(IEnumerable<EmployerTaxValueRow> rows, UpdateEditorContext context)
    {
        var values = new List<EmployerTaxValue>();

        foreach (var row in rows ?? [])
        {
            var code = row?.TaxCode?.Trim().ToUpperInvariant();

            if (string.IsNullOrEmpty(code) || (string.IsNullOrWhiteSpace(row.Rate) && row.From is null))
            {
                continue;
            }

            if (!decimal.TryParse(row.Rate?.Trim(), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var rate))
            {
                context?.Updater.ModelState.AddModelError(Prefix, nameof(EmployerViewModel.TaxValueRows), S["Enter each rate of {0} as a number with a dot for decimals, such as 2.7, or remove the row.", code]);

                continue;
            }

            var value = values.FirstOrDefault(candidate => candidate.TaxCode == code);

            if (value is null)
            {
                value = new EmployerTaxValue { TaxCode = code };
                values.Add(value);
            }

            // A value without its first day is the handler's to refuse, as for a recipe.
            value.Rates.Add(new DatedRate { EffectiveFrom = row.From ?? default, Rate = rate });
        }

        return values;
    }

    private CombinedResult Details(Employer employer)
        => Combine(
            Initialize<EmployerViewModel>("EmployerFields_Edit", model =>
            {
                model.Name = employer.Name;
                model.LegalName = employer.LegalName;
                model.TaxId = employer.TaxId;
                model.CountryPack = employer.CountryPack;
                model.Currency = employer.Currency;
                model.LogoPath = employer.LogoPath;
                model.Active = employer.Status == EmployerStatus.Active;
                model.ShowStatus = _multipleEmployers;
            }).Location(l => l.Zone("Content", "1").Card(_multipleEmployers ? _employerSource : _companySource, "10")),
            Initialize<EmployerViewModel>("EmployerContact_Edit", model =>
            {
                model.SignatoryName = employer.SignatoryName;
                model.SignatoryTitle = employer.SignatoryTitle;
                model.ContactName = employer.ContactName;
                model.ContactEmail = employer.ContactEmail;
                model.ContactPhone = employer.ContactPhone;
            }).Location(l => l.Zone("Content", "1").Card(_signatoryAndContactSource, "20")),
            Initialize<EmployerViewModel>("EmployerRegistrations_Edit", async model =>
            {
                model.WorkJurisdictions = [.. employer.WorkJurisdictions ?? []];

                foreach (var registration in employer.Registrations)
                {
                    model.Registrations.Add(new EmployerRegistrationRow
                    {
                        Jurisdiction = registration.Jurisdiction,
                        Agency = registration.Agency,
                        AccountId = registration.AccountId,
                        DepositFrequency = registration.DepositFrequency,
                        Categories = string.Join(", ", registration.Categories ?? []),
                        CombinedReturnRegistrationId = registration.CombinedReturnRegistrationId,
                    });
                }

                model.JurisdictionOptions = await JurisdictionOptionsAsync(employer);
                model.DepositOptions = DepositOptions(employer);
                model.CategoryOptions = CategoryOptions(employer);
                model.CombinedReturnOptions = await CombinedReturnOptionsAsync(employer);
            }).Location(l => l.Zone("Content", "1").Card(_taxRegistrationsSource, "30")),
            Initialize<EmployerViewModel>("EmployerTaxValues_Edit", async model =>
            {
                model.TaxEditors = await TaxValueEditorsAsync(employer);
            }).Location(l => l.Zone("Content", "1").Card(_assignedRatesSource, "35")),
            Initialize<EmployerViewModel>("EmployerSizeAndPlans_Edit", async model =>
            {
                model.Headcounts = [.. (employer.Headcounts ?? []).Select(count => new EmployerHeadcountRow
                {
                    Jurisdiction = count.Jurisdiction,
                    Employees = count.Employees,
                    From = count.EffectiveFrom == default ? null : count.EffectiveFrom,
                })];
                model.PrivatePlans = [.. (employer.PrivatePlans ?? []).Select(plan => new EmployerPrivatePlanRow
                {
                    Program = plan.Program,
                    Approval = plan.Approval,
                    From = plan.EffectiveFrom == default ? null : plan.EffectiveFrom,
                    To = plan.EffectiveTo,
                })];
                model.JurisdictionOptions = await JurisdictionOptionsAsync(employer);
                model.ProgramOptions = [.. (await RulesAsync())
                    .Where(rule => !string.IsNullOrWhiteSpace(rule.Program) && rule.MonthlyAmount is null)
                    .GroupBy(rule => rule.Program.Trim(), StringComparer.OrdinalIgnoreCase)
                    .OrderBy(group => group.Key, StringComparer.Ordinal)
                    .Select(group => new SelectListItem(group.OrderByDescending(rule => rule.EffectiveFrom).First().Name, group.Key))];
            }).Location(l => l.Zone("Content", "1").Card(_sizeAndPlansSource, "36")),
            Initialize<EmployerViewModel>("EmployerTaxExceptions_Edit", async model =>
            {
                foreach (var exception in employer.TaxExceptions ?? [])
                {
                    model.TaxExceptions.Add(new EmployerTaxExceptionRow
                    {
                        Jurisdiction = exception.Jurisdiction,
                        TaxCode = exception.TaxCode,
                        Reason = exception.Reason,
                        LastDay = exception.LastDay == default ? null : exception.LastDay,
                        RecordedBy = exception.RecordedBy,
                        RecordedOn = exception.RecordedUtc is { } recorded ? await _localClock.ConvertToLocalAsync(new DateTimeOffset(DateTime.SpecifyKind(recorded, DateTimeKind.Utc))) : null,
                    });
                }

                model.JurisdictionOptions = await JurisdictionOptionsAsync(employer);
                model.TaxCodeOptions = [.. (await RulesAsync())
                    .Select(rule => rule.TaxCode)
                    .Concat(_coverage.Taxes.Select(tax => tax.TaxCode))
                    .Where(code => !string.IsNullOrWhiteSpace(code))
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .Order(StringComparer.Ordinal)];
            }).Location(l => l.Zone("Content", "1").Card(_taxExceptionsSource, "37")));

    /// <summary>
    /// Reads the rows of the employer's size. A row without its day or its number is kept, for the handler to refuse as it
    /// does for a recipe.
    /// </summary>
    /// <param name="rows">The rows.</param>
    /// <returns>The numbers.</returns>
    internal static IList<EmployerHeadcount> ReadHeadcounts(IEnumerable<EmployerHeadcountRow> rows)
        => [.. (rows ?? [])
            .Where(row => row is not null && !(string.IsNullOrWhiteSpace(row.Jurisdiction) && row.Employees is null && row.From is null))
            .Select(row => new EmployerHeadcount { Jurisdiction = row.Jurisdiction, Employees = row.Employees ?? -1, EffectiveFrom = row.From ?? default })];

    /// <summary>
    /// Reads the rows of the private plans.
    /// </summary>
    /// <param name="rows">The rows.</param>
    /// <returns>The plans.</returns>
    internal static IList<EmployerPrivatePlan> ReadPrivatePlans(IEnumerable<EmployerPrivatePlanRow> rows)
        => [.. (rows ?? [])
            .Where(row => row is not null && !(string.IsNullOrWhiteSpace(row.Program) && string.IsNullOrWhiteSpace(row.Approval) && row.From is null && row.To is null))
            .Select(row => new EmployerPrivatePlan { Program = row.Program, Approval = row.Approval, EffectiveFrom = row.From ?? default, EffectiveTo = row.To })];

    /// <summary>
    /// Reads the rows of the taxes calculated elsewhere. A row nobody changed keeps who recorded it and when; a new or
    /// changed one is recorded again.
    /// </summary>
    /// <param name="rows">The rows.</param>
    /// <param name="saved">The employer's exceptions so far.</param>
    /// <returns>The exceptions.</returns>
    internal static IList<EmployerTaxException> ReadTaxExceptions(IEnumerable<EmployerTaxExceptionRow> rows, IList<EmployerTaxException> saved)
    {
        var exceptions = new List<EmployerTaxException>();

        foreach (var row in rows ?? [])
        {
            if (row is null || (string.IsNullOrWhiteSpace(row.Jurisdiction) && string.IsNullOrWhiteSpace(row.TaxCode) && string.IsNullOrWhiteSpace(row.Reason) && row.LastDay is null))
            {
                continue;
            }

            var exception = new EmployerTaxException
            {
                Jurisdiction = row.Jurisdiction?.Trim().ToUpperInvariant(),
                TaxCode = string.IsNullOrWhiteSpace(row.TaxCode) ? null : row.TaxCode.Trim().ToUpperInvariant(),
                Reason = row.Reason?.Trim(),
                LastDay = row.LastDay ?? default,
            };

            if ((saved ?? []).FirstOrDefault(other => other.Jurisdiction == exception.Jurisdiction && other.TaxCode == exception.TaxCode && other.Reason == exception.Reason && other.LastDay == exception.LastDay) is { } same)
            {
                exception.RecordedBy = same.RecordedBy;
                exception.RecordedUtc = same.RecordedUtc;
            }

            exceptions.Add(exception);
        }

        return exceptions;
    }

    /// <summary>
    /// The taxes the Assigned Rates card shows: the income tax rules that take each payer's own value and are collected by
    /// one of the employer's registered jurisdictions, in effect today or later, and every tax the employer has values for
    /// (marked unused when no rule takes one any more). A tax code's latest rule names it and gives its default.
    /// </summary>
    internal async Task<IList<EmployerTaxValueEditor>> TaxValueEditorsAsync(Employer employer)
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

    // Taxation's income tax rules, every version.
    private async Task<IReadOnlyList<IncomeTaxRule>> RulesAsync()
        => _rules ??= [.. await _incomeTaxRules.ListAsync()];

    /// <summary>
    /// The jurisdictions to choose from, by code: the tax jurisdictions set up under Taxation (named), the jurisdictions
    /// the income tax rules are for (a country pack's, such as US-MI or CA-QC) and any the employer already has.
    /// </summary>
    private async Task<IList<SelectListItem>> JurisdictionOptionsAsync(Employer employer)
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
            .Concat(_coverage.Taxes.Select(tax => tax.Jurisdiction)))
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

    private List<SelectListItem> DepositOptions(Employer employer)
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

    // The registrations of a state: a combined return is a state's.
    private async Task<List<SelectListItem>> CombinedReturnOptionsAsync(Employer employer)
    {
        var used = employer.Registrations.Select(registration => registration.CombinedReturnRegistrationId).Where(id => !string.IsNullOrEmpty(id)).ToHashSet(StringComparer.Ordinal);
        var options = new List<SelectListItem>();
        var states = (await _jurisdictions.GetAllAsync()).Where(jurisdiction => jurisdiction.Level == JurisdictionLevel.State).Select(jurisdiction => jurisdiction.ItemId).ToHashSet(StringComparer.Ordinal);

        foreach (var store in _salesTaxRegistrations ?? [])
        {
            options.AddRange((await store.GetAllAsync())
                .Where(registration => used.Contains(registration.ItemId) || (registration.IsActive && !string.IsNullOrEmpty(registration.JurisdictionId) && states.Contains(registration.JurisdictionId)))
                .OrderBy(registration => registration.Name, StringComparer.CurrentCultureIgnoreCase)
                .Select(registration => new SelectListItem(string.IsNullOrEmpty(registration.Name) ? registration.JurisdictionId : registration.Name, registration.ItemId)));
        }

        return options;
    }

    private List<SelectListItem> CategoryOptions(Employer employer)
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

    private async Task<ShapeResult> AddressAsync(AddressEditorViewModel address)
    {
        var editor = await _shapeFactory.CreateAddressEditorAsync(address, $"{Prefix}Address.{nameof(EmployerAddressViewModel.Address)}");

        return Initialize<EmployerAddressViewModel>("EmployerAddress_Edit", model =>
        {
            model.Address = address;
            model.AddressEditor = editor;
        }).Location(l => l.Zone("Content", "3").Card(_addressSource, "40"));
    }

    private static AddressEditorOptions AddressOptions(string country)
        => new()
        {
            ShowName = false,
            ShowCompany = false,
            DefaultCountry = string.IsNullOrWhiteSpace(country) ? null : country,
        };
}
