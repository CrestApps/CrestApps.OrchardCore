using System.Globalization;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Addresses.Core.Editing;
using CrestApps.OrchardCore.Payroll.Core.Services;
using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.Payroll.Services;
using CrestApps.OrchardCore.Payroll.ViewModels;
using CrestApps.OrchardCore.Taxation.Core;
using CrestApps.OrchardCore.Taxation.Models;
using CrestApps.OrchardCore.Taxation.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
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
    private readonly ILocalClock _localClock;
    private readonly EmployerTaxChoices _choices;
    private readonly IAuthorizationService _authorizationService;
    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly bool _multipleEmployers;

    internal readonly IStringLocalizer S;

    public EmployerDisplayDriver(
        IAddressEditorService addressEditor,
        IShapeFactory shapeFactory,
        ISiteService siteService,
        EmployerTaxChoices choices,
        IOptions<PayrollEmployerOptions> employerOptions,
        ILocalClock localClock,
        IAuthorizationService authorizationService,
        IHttpContextAccessor httpContextAccessor,
        IStringLocalizer<EmployerDisplayDriver> stringLocalizer)
    {
        _addressEditor = addressEditor;
        _shapeFactory = shapeFactory;
        _siteService = siteService;
        _choices = choices;
        _multipleEmployers = employerOptions?.Value.MultipleEmployers ?? false;
        _localClock = localClock;
        _authorizationService = authorizationService;
        _httpContextAccessor = httpContextAccessor;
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
        EmployerTaxValues.MoveLegacyRates(employer, await _choices.RulesAsync());

        return Combine(
            Details(employer),
            await AddressAsync(await _addressEditor.BuildAsync(employer.Address, AddressOptions(employer.Address?.Country))));
    }

    public override async Task<IDisplayResult> UpdateAsync(Employer employer, UpdateEditorContext context)
    {
        var model = new EmployerViewModel();

        await context.Updater.TryUpdateModelAsync(model, Prefix);

        // The card shows an older employer's registration rates on their taxes, and posts them back as such.
        EmployerTaxValues.MoveLegacyRates(employer, await _choices.RulesAsync());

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

        var registrations = ReadRegistrations(model.Registrations);

        // The link changes what a sales tax return says, which is the work of whoever prepares those.
        if (ChangesCombinedReturns(employer.Registrations, registrations) && !await MayManageReturnsAsync())
        {
            context.Updater.ModelState.AddModelError(Prefix, nameof(EmployerViewModel.Registrations), S["You need the permission to manage tax returns to change which return a state's withholding goes on."]);
        }

        employer.Registrations = registrations;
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

    private async Task<bool> MayManageReturnsAsync()
        => _httpContextAccessor.HttpContext?.User is { } user && await _authorizationService.AuthorizeAsync(user, TaxationPermissions.ManageTaxReturns);

    /// <summary>
    /// Says whether the returns the withholding of each state goes on change. A registration that is gone altogether
    /// changes none.
    /// </summary>
    /// <param name="before">The registrations as stored.</param>
    /// <param name="after">The registrations as typed.</param>
    /// <returns><see langword="true"/> when they do.</returns>
    internal static bool ChangesCombinedReturns(IEnumerable<EmployerTaxRegistration> before, IEnumerable<EmployerTaxRegistration> after)
    {
        var stored = (before ?? []).ToLookup(registration => registration.Jurisdiction, registration => registration.CombinedReturnRegistrationId, StringComparer.OrdinalIgnoreCase);

        return after
            .GroupBy(registration => registration.Jurisdiction, registration => registration.CombinedReturnRegistrationId, StringComparer.OrdinalIgnoreCase)
            .Any(state => !state.Where(id => !string.IsNullOrEmpty(id)).ToHashSet(StringComparer.Ordinal).SetEquals(stored[state.Key].Where(id => !string.IsNullOrEmpty(id))));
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

                model.JurisdictionOptions = await _choices.JurisdictionsAsync(employer);
                model.DepositOptions = _choices.DepositSchedules(employer);
                model.CategoryOptions = _choices.Categories(employer);
                model.CombinedReturnOptions = await _choices.CombinedReturnsAsync(employer);
            }).Location(l => l.Zone("Content", "1").Card(_taxRegistrationsSource, "30")),
            Initialize<EmployerViewModel>("EmployerTaxValues_Edit", async model =>
            {
                model.TaxEditors = await _choices.TaxValueEditorsAsync(employer);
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
                model.JurisdictionOptions = await _choices.JurisdictionsAsync(employer);
                model.ProgramOptions = await _choices.ProgramsAsync();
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

                model.JurisdictionOptions = await _choices.JurisdictionsAsync(employer);
                model.TaxCodeOptions = await _choices.TaxCodesAsync();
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
