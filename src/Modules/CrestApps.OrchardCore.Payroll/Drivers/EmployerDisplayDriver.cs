using System.Globalization;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Addresses.Core.Editing;
using CrestApps.OrchardCore.Payroll.Models;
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
using OrchardCore.Mvc.ModelBinding;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.Payroll.Drivers;

/// <summary>
/// The rows of the employer list and the employer editor: details, contact, tax registrations and the address. The
/// company's own payroll edits the company with it, as "Company" and with no "Runs payroll" switch; Multiple Employers
/// edits every employer.
/// </summary>
internal sealed class EmployerDisplayDriver : DisplayDriver<Employer>
{
    private readonly IAddressEditorService _addressEditor;
    private readonly IShapeFactory _shapeFactory;
    private readonly ISiteService _siteService;
    private readonly INamedCatalog<TaxJurisdiction> _jurisdictions;
    private readonly IIncomeTaxRuleManager _incomeTaxRules;
    private readonly IncomeTaxCategoryOptions _categories;
    private readonly IStringLocalizerFactory _localizerFactory;
    private readonly bool _multipleEmployers;

    internal readonly IStringLocalizer S;

    public EmployerDisplayDriver(
        IAddressEditorService addressEditor,
        IShapeFactory shapeFactory,
        ISiteService siteService,
        INamedCatalog<TaxJurisdiction> jurisdictions,
        IIncomeTaxRuleManager incomeTaxRules,
        IOptions<IncomeTaxCategoryOptions> categories,
        IStringLocalizerFactory localizerFactory,
        IOptions<PayrollEmployerOptions> employerOptions,
        IStringLocalizer<EmployerDisplayDriver> stringLocalizer)
    {
        _multipleEmployers = employerOptions?.Value.MultipleEmployers ?? false;
        _addressEditor = addressEditor;
        _shapeFactory = shapeFactory;
        _siteService = siteService;
        _jurisdictions = jurisdictions;
        _incomeTaxRules = incomeTaxRules;
        _categories = categories?.Value ?? new IncomeTaxCategoryOptions();
        _localizerFactory = localizerFactory;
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

        return Combine(
            Details(employer),
            await AddressAsync(await _addressEditor.BuildAsync(employer.Address, AddressOptions(employer.Address?.Country))));
    }

    public override async Task<IDisplayResult> UpdateAsync(Employer employer, UpdateEditorContext context)
    {
        var model = new EmployerViewModel();

        await context.Updater.TryUpdateModelAsync(model, Prefix);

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
        employer.Registrations = ReadRegistrations(model.Registrations, context);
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
    /// Reads the registration rows: rows of the same jurisdiction, agency and account are one registration with several
    /// dated rates. A rate is typed with a dot for decimals.
    /// </summary>
    /// <param name="rows">The rows.</param>
    /// <param name="context">The editor context, for errors; or <see langword="null"/>.</param>
    /// <returns>The registrations.</returns>
    internal IList<EmployerTaxRegistration> ReadRegistrations(IEnumerable<EmployerRegistrationRow> rows, UpdateEditorContext context)
    {
        var registrations = new List<EmployerTaxRegistration>();

        foreach (var row in rows ?? [])
        {
            if (row is null || (string.IsNullOrWhiteSpace(row.Jurisdiction) && string.IsNullOrWhiteSpace(row.Agency) && string.IsNullOrWhiteSpace(row.AccountId) && string.IsNullOrWhiteSpace(row.Rate)))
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
                };
                registrations.Add(registration);
            }

            if (string.IsNullOrWhiteSpace(row.Rate))
            {
                continue;
            }

            if (decimal.TryParse(row.Rate.Trim(), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var rate))
            {
                // A rate without its first day is the handler's to refuse, as for a recipe.
                registration.Rates.Add(new DatedRate { EffectiveFrom = row.RateFrom ?? default, Rate = rate });
            }
            else
            {
                context?.Updater.ModelState.AddModelError(Prefix, nameof(EmployerViewModel.Registrations), S["A registration's rate needs a number with a dot for decimals, such as 2.7."]);
            }
        }

        return registrations;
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
            }).Location(l => l.Zone("Content", "1").Card(_multipleEmployers ? S["Employer"] : S["Company"], "10")),
            Initialize<EmployerViewModel>("EmployerContact_Edit", model =>
            {
                model.SignatoryName = employer.SignatoryName;
                model.SignatoryTitle = employer.SignatoryTitle;
                model.ContactName = employer.ContactName;
                model.ContactEmail = employer.ContactEmail;
                model.ContactPhone = employer.ContactPhone;
            }).Location(l => l.Zone("Content", "1").Card(S["Signatory and Contact"], "20")),
            Initialize<EmployerViewModel>("EmployerRegistrations_Edit", async model =>
            {
                model.WorkJurisdictions = [.. employer.WorkJurisdictions ?? []];

                foreach (var registration in employer.Registrations)
                {
                    var rates = registration.Rates.Count == 0 ? [null] : registration.Rates.OrderBy(rate => rate.EffectiveFrom).Cast<DatedRate>().ToList();

                    foreach (var rate in rates)
                    {
                        model.Registrations.Add(new EmployerRegistrationRow
                        {
                            Jurisdiction = registration.Jurisdiction,
                            Agency = registration.Agency,
                            AccountId = registration.AccountId,
                            DepositFrequency = registration.DepositFrequency,
                            Categories = string.Join(", ", registration.Categories ?? []),
                            Rate = rate?.Rate.ToString("0.####", CultureInfo.InvariantCulture),
                            RateFrom = rate?.EffectiveFrom,
                        });
                    }
                }

                model.JurisdictionOptions = await JurisdictionOptionsAsync(employer);
                model.DepositOptions = DepositOptions(employer);
                model.CategoryOptions = CategoryOptions(employer);
            }).Location(l => l.Zone("Content", "1").Card(S["Tax Registrations"], "30")));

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

        foreach (var rule in await _incomeTaxRules.ListAsync())
        {
            foreach (var code in new[] { rule.Jurisdiction, rule.CollectedBy })
            {
                if (!string.IsNullOrWhiteSpace(code))
                {
                    names.TryAdd(code.Trim().ToUpperInvariant(), null);
                }
            }
        }

        foreach (var code in employer.Registrations.Select(registration => registration.Jurisdiction).Concat(employer.WorkJurisdictions ?? []))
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
        List<SelectListItem> options =
        [
            new(S["Monthly"], DepositSchedules.Monthly),
            new(S["Semi-weekly (US)"], DepositSchedules.SemiWeekly),
            new(S["Quarterly"], DepositSchedules.Quarterly),
            new(S["Quarterly, by the 15th (Canada)"], DepositSchedules.QuarterlyMidMonth),
            new(S["Twice a month (Canada)"], DepositSchedules.TwiceMonthly),
            new(S["Four times a month (Canada)"], DepositSchedules.FourTimesMonthly),
            new(S["Once a year"], DepositSchedules.Annual),
        ];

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
        }).Location(l => l.Zone("Content", "3").Card(S["Address"], "40"));
    }

    private static AddressEditorOptions AddressOptions(string country)
        => new()
        {
            ShowName = false,
            ShowCompany = false,
            DefaultCountry = string.IsNullOrWhiteSpace(country) ? null : country,
        };
}
