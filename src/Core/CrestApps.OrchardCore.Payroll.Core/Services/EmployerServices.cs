using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using CrestApps.Core.Handlers;
using CrestApps.Core.Models;
using CrestApps.Core.Services;
using CrestApps.Core.Support;
using CrestApps.OrchardCore.Core.Deployments;
using CrestApps.OrchardCore.Core.Security;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.Parties.Services;
using CrestApps.OrchardCore.Payroll.Core.Canada;
using CrestApps.OrchardCore.Payroll.Core.UnitedStates;
using CrestApps.OrchardCore.Payroll.Core.Indexes;
using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.Payroll.Services;
using CrestApps.OrchardCore.Taxation.Models;
using CrestApps.OrchardCore.Taxation.Services;
using CrestApps.OrchardCore.YesSql.Core.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging;
using OrchardCore.Modules;
using OrchardCore.Security.Permissions;
using YesSql;
using YesSql.Services;

namespace CrestApps.OrchardCore.Payroll.Core.Services;

/// <summary>
/// Stores employers in the Payroll collection. An employer a module still uses is not deleted.
/// </summary>
public sealed class EmployerStore : DocumentCatalog<Employer, PayrollEmployerIndex>
{
    private readonly IEnumerable<IEmployerUsage> _usages;
    private readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="EmployerStore"/> class.
    /// </summary>
    /// <param name="session">The session.</param>
    /// <param name="usages">What uses employers.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public EmployerStore(ISession session, IEnumerable<IEmployerUsage> usages, IStringLocalizer<EmployerStore> stringLocalizer)
        : base(session)
    {
        CollectionName = PayrollConstants.CollectionName;
        _usages = usages;
        S = stringLocalizer;
    }

    /// <summary>
    /// Lists the employers by name.
    /// </summary>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The employers.</returns>
    public async Task<IReadOnlyList<Employer>> ListAsync(CancellationToken cancellationToken = default)
        => (await Session.Query<Employer, PayrollEmployerIndex>(collection: CollectionName).OrderBy(index => index.Name).ListAsync(cancellationToken)).ToList();

    /// <summary>
    /// Finds an employer by name.
    /// </summary>
    /// <param name="name">The name.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The employer, or <see langword="null"/>.</returns>
    public Task<Employer> FindByNameAsync(string name, CancellationToken cancellationToken = default)
    {
        var trimmed = name?.Trim();

        return Session.Query<Employer, PayrollEmployerIndex>(index => index.Name == trimmed, collection: CollectionName).FirstOrDefaultAsync(cancellationToken);
    }

    /// <inheritdoc />
    protected override async ValueTask DeletingAsync(Employer entry)
    {
        foreach (var usage in _usages)
        {
            if ((await usage.GetUsagesAsync(entry)) is { Count: > 0 } uses)
            {
                throw new InvalidOperationException(S["The employer is in use: {0}", string.Join(", ", uses)]);
            }
        }
    }
}

/// <summary>
/// Manages employers.
/// </summary>
public sealed class EmployerManager : CatalogManager<Employer>, IEmployerManager
{
    /// <summary>
    /// Initializes a new instance of the <see cref="EmployerManager"/> class.
    /// </summary>
    /// <param name="store">The store.</param>
    /// <param name="handlers">The handlers.</param>
    /// <param name="logger">The logger.</param>
    public EmployerManager(EmployerStore store, IEnumerable<ICatalogEntryHandler<Employer>> handlers, ILogger<CatalogManager<Employer>> logger)
        : base(store, handlers, logger)
    {
    }
}

/// <summary>
/// Stamps employers and checks them: a unique name, a three-letter currency, registrations with a jurisdiction and
/// rates in range.
/// </summary>
public sealed class EmployerHandler : CatalogEntryHandlerBase<Employer>
{
    private readonly EmployerStore _store;
    private readonly IClock _clock;
    private readonly IServiceProvider _services;
    private readonly ILogger _logger;
    private IReadOnlyList<IncomeTaxRule> _rules;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="EmployerHandler"/> class.
    /// </summary>
    /// <param name="store">The store.</param>
    /// <param name="clock">The clock.</param>
    /// <param name="services">The services, for Taxation's income tax rules.</param>
    /// <param name="logger">The logger.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public EmployerHandler(EmployerStore store, IClock clock, IServiceProvider services, ILogger<EmployerHandler> logger, IStringLocalizer<EmployerHandler> stringLocalizer)
    {
        _store = store;
        _clock = clock;
        _services = services;
        _logger = logger;
        S = stringLocalizer;
    }

    /// <inheritdoc />
    public override async Task InitializingAsync(InitializingContext<Employer> context, CancellationToken cancellationToken = default)
    {
        // A recipe or a deployment plan hands the values in; a page sets them itself and passes none.
        CatalogDeploymentSerializer.Populate(context.Model, context.Data);
        await MoveLegacyRatesAsync(context.Model);
        Normalize(context.Model);
    }

    /// <inheritdoc />
    public override Task InitializedAsync(InitializedContext<Employer> context, CancellationToken cancellationToken = default)
    {
        context.Model.CreatedUtc = _clock.UtcNow;

        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public override Task CreatingAsync(CreatingContext<Employer> context, CancellationToken cancellationToken = default)
    {
        Normalize(context.Model);
        StampExceptions(context.Model);

        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public override async Task UpdatingAsync(UpdatingContext<Employer> context, CancellationToken cancellationToken = default)
    {
        CatalogDeploymentSerializer.Populate(context.Model, context.Data);
        await MoveLegacyRatesAsync(context.Model);
        Normalize(context.Model);
        StampExceptions(context.Model);
        context.Model.ModifiedUtc = _clock.UtcNow;
    }

    // A recipe or deployment plan written before rates were kept by tax code carries them on its registrations.
    private async Task MoveLegacyRatesAsync(Employer employer)
    {
        var move = EmployerTaxValues.MoveLegacyRates(employer, await RulesAsync());

        if (move.Dropped.Count > 0)
        {
            _logger.LogWarning("The rates of the {Jurisdictions} registrations of employer {Employer} were dropped: no income tax rule takes each payer's rate from them.", string.Join(", ", move.Dropped).SanitizeLogValue(), employer.Name.SanitizeLogValue());
        }
    }

    // Taxation's income tax rules, every version, for the kind of value each tax code takes.
    private async Task<IReadOnlyList<IncomeTaxRule>> RulesAsync()
        => _rules ??= _services.GetService<IIncomeTaxRuleManager>() is { } manager ? [.. await manager.ListAsync()] : [];

    // Who recorded a tax exception and when, once: a deployment plan carries both.
    private void StampExceptions(Employer employer)
    {
        foreach (var exception in employer.TaxExceptions.Where(exception => exception.RecordedUtc is null))
        {
            exception.RecordedUtc = _clock.UtcNow;

            // Whoever saves it records it: a name handed in without its time is nobody's word.
            exception.RecordedBy = _services.GetService<Microsoft.AspNetCore.Http.IHttpContextAccessor>()?.HttpContext?.User?.Identity?.Name;
        }
    }

    // Trims and upper-cases what a page, a recipe or a deployment plan typed.
    private static void Normalize(Employer item)
    {
        item.Name = item.Name?.Trim();
        item.LegalName = string.IsNullOrWhiteSpace(item.LegalName) ? null : item.LegalName.Trim();
        item.TaxId = string.IsNullOrWhiteSpace(item.TaxId) ? null : item.TaxId.Trim();
        item.Currency = string.IsNullOrWhiteSpace(item.Currency) ? null : item.Currency.Trim().ToUpperInvariant();
        item.CountryPack = string.IsNullOrWhiteSpace(item.CountryPack) ? null : item.CountryPack.Trim().ToUpperInvariant();
        item.WorkJurisdictions = [.. (item.WorkJurisdictions ?? [])
            .Where(jurisdiction => !string.IsNullOrWhiteSpace(jurisdiction))
            .Select(jurisdiction => jurisdiction.Trim().ToUpperInvariant())
            .Distinct(StringComparer.Ordinal)];

        foreach (var registration in item.Registrations ?? [])
        {
            registration.Categories = [.. (registration.Categories ?? [])
                .Where(category => !string.IsNullOrWhiteSpace(category))
                .Select(category => category.Trim())
                .Distinct(StringComparer.OrdinalIgnoreCase)];
        }

        foreach (var value in item.TaxValues ??= [])
        {
            value.TaxCode = value.TaxCode?.Trim().ToUpperInvariant();
            value.Rates = [.. (value.Rates ?? []).Where(rate => rate is not null).OrderBy(rate => rate.EffectiveFrom)];
        }

        item.TaxExceptions = [.. (item.TaxExceptions ?? []).Where(exception => exception is not null)];

        foreach (var exception in item.TaxExceptions)
        {
            exception.Jurisdiction = string.IsNullOrWhiteSpace(exception.Jurisdiction) ? null : exception.Jurisdiction.Trim().ToUpperInvariant();
            exception.TaxCode = string.IsNullOrWhiteSpace(exception.TaxCode) ? null : exception.TaxCode.Trim().ToUpperInvariant();
            exception.Reason = string.IsNullOrWhiteSpace(exception.Reason) ? null : exception.Reason.Trim();
        }

        item.Headcounts = [.. (item.Headcounts ?? []).Where(count => count is not null).OrderBy(count => count.Jurisdiction, StringComparer.OrdinalIgnoreCase).ThenBy(count => count.EffectiveFrom)];

        foreach (var count in item.Headcounts)
        {
            count.Jurisdiction = string.IsNullOrWhiteSpace(count.Jurisdiction) ? null : count.Jurisdiction.Trim().ToUpperInvariant();
        }

        item.PrivatePlans = [.. (item.PrivatePlans ?? []).Where(plan => plan is not null)];

        foreach (var plan in item.PrivatePlans)
        {
            plan.Program = string.IsNullOrWhiteSpace(plan.Program) ? null : plan.Program.Trim().ToUpperInvariant();
            plan.Approval = string.IsNullOrWhiteSpace(plan.Approval) ? null : plan.Approval.Trim();
        }
    }

    /// <inheritdoc />
    public override async Task ValidatingAsync(ValidatingContext<Employer> context, CancellationToken cancellationToken = default)
    {
        var item = context.Model;

        Normalize(item);

        if (string.IsNullOrEmpty(item.Name))
        {
            context.Result.Fail(new ValidationResult(S["The name is required."], [nameof(Employer.Name)]));
        }
        else if (await _store.FindByNameAsync(item.Name, cancellationToken) is { } other && other.ItemId != item.ItemId)
        {
            context.Result.Fail(new ValidationResult(S["Another employer is named {0}.", item.Name], [nameof(Employer.Name)]));
        }

        if (item.Currency is not null && (item.Currency.Length != 3 || !item.Currency.All(char.IsAsciiLetter)))
        {
            context.Result.Fail(new ValidationResult(S["The currency is a three-letter code, such as USD."], [nameof(Employer.Currency)]));
        }

        foreach (var registration in item.Registrations ?? [])
        {
            registration.Jurisdiction = registration.Jurisdiction?.Trim().ToUpperInvariant();

            if (string.IsNullOrEmpty(registration.Jurisdiction))
            {
                context.Result.Fail(new ValidationResult(S["Each tax registration needs a jurisdiction, such as US or US-CA."], [nameof(Employer.Registrations)]));
            }

        }

        await EmployerCombinedReturns.ValidateAsync(_services, context, item, HelperLocalizer.Of(_services, typeof(EmployerCombinedReturns), S), cancellationToken);
        await ValidateTaxValuesAsync(context, item);
        ValidateTaxExceptions(context, item);
        ValidateSizeAndPlans(context, item);

        if (item.GetUnitedStatesSettings().Form944Years.Any(year => year is < 2006 or > 2999))
        {
            context.Result.Fail(new ValidationResult(S["A year of Form 944 has four digits, from 2006 on."], [nameof(UnitedStatesEmployerSettings.Form944Years)]));
        }

        var unitedStates = item.GetUnitedStatesSettings();

        if (!string.IsNullOrEmpty(unitedStates.IndustryCode) && !(unitedStates.IndustryCode.Length == 6 && unitedStates.IndustryCode.All(char.IsAsciiDigit)))
        {
            context.Result.Fail(new ValidationResult(S["The industry code has six digits."], [nameof(UnitedStatesEmployerSettings.IndustryCode)]));
        }

        if (!string.IsNullOrEmpty(unitedStates.TexasCountyCode) && !(unitedStates.TexasCountyCode.Length == 3 && unitedStates.TexasCountyCode.All(char.IsAsciiDigit)))
        {
            context.Result.Fail(new ValidationResult(S["A Texas county code has three digits, such as 201 for Harris."], [nameof(UnitedStatesEmployerSettings.TexasCountyCode)]));
        }

        // A PIN kept as a secret, or protected by another site's keys, is checked when the file is written.
        if (!string.IsNullOrEmpty(unitedStates.SsaSignaturePin) && string.IsNullOrEmpty(unitedStates.SsaSignaturePinSecretName)
            && await _services.ReadSecretAsync(UnitedStatesEmployerSettings.SsaSignaturePinPurpose, new StoredSecret(unitedStates.SsaSignaturePin, null), logger: null) is { } pin
            && !UnitedStatesEfw2.IsSignaturePin(pin))
        {
            context.Result.Fail(new ValidationResult(S["This isn't an employer signature PIN. Enter it as the Social Security Administration shows it: a capital S, six digits and a check digit, with hyphens."], [nameof(UnitedStatesEmployerSettings.SsaSignaturePin)]));
        }

        if (unitedStates.TexasEmployeesOutsideCounty < 0)
        {
            context.Result.Fail(new ValidationResult(S["The number of employees outside the county can't be below zero."], [nameof(UnitedStatesEmployerSettings.TexasEmployeesOutsideCounty)]));
        }

        // The T4's box 45 takes one of the CRA's five dental benefits codes.
        if (item.GetCanadaSettings().DentalBenefitsCode is { } dental && !CanadaEmployerSettings.IsDentalBenefitsCode(dental))
        {
            context.Result.Fail(new ValidationResult(S["Choose one of the five dental benefits codes."], [nameof(CanadaEmployerSettings.DentalBenefitsCode)]));
        }

        if (item.GetCanadaSettings().PensionPlanNumber is { Length: > 0 } plan && !CanadaEmployerSettings.IsPensionPlanNumber(plan))
        {
            context.Result.Fail(new ValidationResult(S["A pension plan's registration number has seven digits."], [nameof(CanadaEmployerSettings.PensionPlanNumber)]));
        }

        await ValidateCanadaLeviesAsync(context, item, cancellationToken);
        ValidateCanadaRemittances(context, item);
    }

    // The amounts the remitter types start at go up from quarterly to twice a month.
    private void ValidateCanadaRemittances(ValidatingContext<Employer> context, Employer item)
    {
        if (item.GetCanadaSettings().Remittances is not { } rules)
        {
            return;
        }

        var amounts = new[] { rules.QuarterlyUpTo, rules.MonthlyUpTo, rules.TwiceMonthlyUpTo }.Where(amount => amount is not null).Select(amount => amount.Value).ToList();

        if (rules.MonthlyUpTo is null != rules.TwiceMonthlyUpTo is null || (rules.QuarterlyUpTo is not null && rules.MonthlyUpTo is null))
        {
            context.Result.Fail(new ValidationResult(S["Enter the average monthly amounts of the monthly and the twice-monthly remitter types together, or neither."], [nameof(CanadaEmployerSettings.Remittances)]));
        }
        else if (amounts.Any(amount => amount < 0) || amounts.Zip(amounts.Skip(1)).Any(pair => pair.First >= pair.Second))
        {
            context.Result.Fail(new ValidationResult(S["The average monthly amounts of the remitter types go up: quarterly, then monthly, then twice a month."], [nameof(CanadaEmployerSettings.Remittances)]));
        }
    }

    // One set of figures for each levy and year, with the payroll estimate an exemption or a credit is spread over.
    private async Task ValidateCanadaLeviesAsync(ValidatingContext<Employer> context, Employer item, CancellationToken cancellationToken)
    {
        var levies = item.GetCanadaSettings().Levies ?? [];

        if (levies.Count == 0)
        {
            return;
        }

        var codes = _services.GetService<ITaxAgencyManager>() is { } agencies ? CanadaLevies.TaxCodes(await agencies.ListLeviesAsync(cancellationToken)) : new HashSet<string>();

        foreach (var levy in levies)
        {
            if (!codes.Contains(levy.TaxCode ?? string.Empty))
            {
                context.Result.Fail(new ValidationResult(S["Choose the tax of each employer levy."], [nameof(CanadaEmployerSettings.Levies)]));
            }
            else if (levy.Year is < 2000 or > 2100)
            {
                context.Result.Fail(new ValidationResult(S["Enter the year the figures of {0} are for.", levy.TaxCode], [nameof(CanadaEmployerSettings.Levies)]));
            }
            else if (levy.Rate is < 0 or > 100 || levy.Exemption < 0 || levy.Credit < 0 || levy.EstimatedPayroll < 0)
            {
                context.Result.Fail(new ValidationResult(S["The figures of {0} for {1} can't be below zero, and its rate is a percent up to 100.", levy.TaxCode, levy.Year], [nameof(CanadaEmployerSettings.Levies)]));
            }
            else if ((levy.Exemption > 0 || levy.Credit > 0) && levy.EstimatedPayroll is null or 0)
            {
                context.Result.Fail(new ValidationResult(S["Enter the estimated payroll of {0} for {1}: the exemption and the credit are spread over the year's pays with it.", levy.TaxCode, levy.Year], [nameof(CanadaEmployerSettings.Levies)]));
            }
        }

        foreach (var repeated in levies.GroupBy(levy => (levy.TaxCode?.ToUpperInvariant(), levy.Year)).Where(group => group.Key.Item1 is not null && group.Count() > 1))
        {
            context.Result.Fail(new ValidationResult(S["{0} has figures for {1} more than once. Keep one.", repeated.Key.Item1, repeated.Key.Year], [nameof(CanadaEmployerSettings.Levies)]));
        }
    }

    // An exception names where, why and until when: it lets a run go on without a tax that may be owed.
    private void ValidateTaxExceptions(ValidatingContext<Employer> context, Employer item)
    {
        foreach (var exception in item.TaxExceptions)
        {
            if (exception.Jurisdiction is null)
            {
                context.Result.Fail(new ValidationResult(S["Each tax calculated elsewhere needs a jurisdiction, such as US or US-CA."], [nameof(Employer.TaxExceptions)]));

                continue;
            }

            if (exception.Reason is null)
            {
                context.Result.Fail(new ValidationResult(S["Say who calculates the taxes of {0} and why they aren't calculated here.", exception.TaxCode ?? exception.Jurisdiction], [nameof(Employer.TaxExceptions)]));
            }

            if (exception.LastDay == default)
            {
                context.Result.Fail(new ValidationResult(S["Enter the last pay date the taxes of {0} are calculated elsewhere.", exception.TaxCode ?? exception.Jurisdiction], [nameof(Employer.TaxExceptions)]));
            }
        }
    }

    // A size names where, how many and from when; a private plan names its program, its approval and its days. Both change
    // what is taken from people's pay, so neither is guessed.
    private void ValidateSizeAndPlans(ValidatingContext<Employer> context, Employer item)
    {
        foreach (var count in item.Headcounts)
        {
            if (count.Jurisdiction is null || count.EffectiveFrom == default || count.Employees < 0)
            {
                context.Result.Fail(new ValidationResult(S["Each employer size needs a jurisdiction, a number of employees and the first pay date it applies to."], [nameof(Employer.Headcounts)]));
            }
        }

        if (item.Headcounts.GroupBy(count => (count.Jurisdiction, count.EffectiveFrom)).FirstOrDefault(group => group.Count() > 1) is { } twice)
        {
            context.Result.Fail(new ValidationResult(S["{0} has two employer sizes that start the same day.", twice.Key.Jurisdiction ?? string.Empty], [nameof(Employer.Headcounts)]));
        }

        foreach (var plan in item.PrivatePlans)
        {
            if (plan.Program is null || plan.Approval is null || plan.EffectiveFrom == default)
            {
                context.Result.Fail(new ValidationResult(S["Each private plan needs the program it replaces, its approval and the first pay date it covers."], [nameof(Employer.PrivatePlans)]));
            }
            else if (plan.EffectiveTo < plan.EffectiveFrom)
            {
                context.Result.Fail(new ValidationResult(S["The private plan of {0} ends before it starts.", plan.Program], [nameof(Employer.PrivatePlans)]));
            }
        }
    }

    // One entry per tax, each value from a day on, within what the tax's rule takes: a percent from 0 to 100 for a rate,
    // more than zero for a multiplier. A value for a code no rule takes one for is kept and shown as unused.
    private async Task ValidateTaxValuesAsync(ValidatingContext<Employer> context, Employer item)
    {
        var rules = await RulesAsync();
        var seen = new HashSet<string>(StringComparer.Ordinal);

        foreach (var value in item.TaxValues ?? [])
        {
            if (string.IsNullOrEmpty(value.TaxCode))
            {
                context.Result.Fail(new ValidationResult(S["Each assigned rate needs the tax code it is for."], [nameof(Employer.TaxValues)]));

                continue;
            }

            if (!seen.Add(value.TaxCode))
            {
                context.Result.Fail(new ValidationResult(S["The tax {0} has its rates twice. Keep one entry per tax.", value.TaxCode], [nameof(Employer.TaxValues)]));
            }

            if (value.Rates.Any(rate => rate.EffectiveFrom == default))
            {
                context.Result.Fail(new ValidationResult(S["Each rate of {0} needs the day it starts.", value.TaxCode], [nameof(Employer.TaxValues)]));
            }

            if (value.Rates.GroupBy(rate => rate.EffectiveFrom).Any(group => group.Count() > 1))
            {
                context.Result.Fail(new ValidationResult(S["{0} has two rates that start the same day.", value.TaxCode], [nameof(Employer.TaxValues)]));
            }

            var kind = EmployerTaxValues.KindOf(rules, value.TaxCode);

            if (kind == IncomeTaxPayerValueKinds.Multiplier)
            {
                if (value.Rates.Any(rate => rate.Rate is <= 0))
                {
                    context.Result.Fail(new ValidationResult(S["The multiplier of {0} is more than zero.", value.TaxCode], [nameof(Employer.TaxValues)]));
                }
            }
            else if (kind == IncomeTaxPayerValueKinds.HourlyAmount)
            {
                if (value.Rates.Any(rate => rate.Rate is < 0))
                {
                    context.Result.Fail(new ValidationResult(S["The amount of {0} for each hour is zero or more.", value.TaxCode], [nameof(Employer.TaxValues)]));
                }
            }
            else if (value.Rates.Any(rate => rate.Rate is < 0 or > 100))
            {
                context.Result.Fail(new ValidationResult(S["The rate of {0} is a percent from 0 to 100.", value.TaxCode], [nameof(Employer.TaxValues)]));
            }
        }
    }
}

/// <summary>
/// Answers which employers a user may act on with a permission: every one with the global permission, otherwise the
/// employers of the per-employer permissions they hold.
/// </summary>
public sealed class PayrollScopeService : IPayrollScopeService
{
    private readonly IAuthorizationService _authorizationService;
    private readonly EmployerStore _employers;

    /// <summary>
    /// Initializes a new instance of the <see cref="PayrollScopeService"/> class.
    /// </summary>
    /// <param name="authorizationService">The authorization service.</param>
    /// <param name="employers">The employers.</param>
    public PayrollScopeService(IAuthorizationService authorizationService, EmployerStore employers)
    {
        _authorizationService = authorizationService;
        _employers = employers;
    }

    /// <inheritdoc />
    public async Task<PayrollScope> GetScopeAsync(ClaimsPrincipal user, Permission permission, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(permission);

        if (user is null)
        {
            return PayrollScope.None;
        }

        if (await _authorizationService.AuthorizeAsync(user, permission))
        {
            return PayrollScope.Everyone;
        }

        var allowed = new List<string>();

        foreach (var employer in await _employers.ListAsync(cancellationToken))
        {
            if (await _authorizationService.AuthorizeAsync(user, PayrollPermissionTemplates.For(permission, employer.ItemId, employer.Name)))
            {
                allowed.Add(employer.ItemId);
            }
        }

        return new PayrollScope(false, allowed);
    }

    /// <inheritdoc />
    public async Task<bool> AuthorizeAsync(ClaimsPrincipal user, Permission permission, string employerId)
    {
        ArgumentNullException.ThrowIfNull(permission);

        if (user is null)
        {
            return false;
        }

        if (await _authorizationService.AuthorizeAsync(user, permission))
        {
            return true;
        }

        return !string.IsNullOrEmpty(employerId) && await _authorizationService.AuthorizeAsync(user, PayrollPermissionTemplates.For(permission, employerId));
    }
}

/// <summary>
/// Finds employers as parties, such as the payer of a check.
/// </summary>
public sealed class EmployerPartySource : IPartySource
{
    private readonly EmployerStore _employers;

    /// <summary>
    /// Initializes a new instance of the <see cref="EmployerPartySource"/> class.
    /// </summary>
    /// <param name="employers">The employers.</param>
    public EmployerPartySource(EmployerStore employers)
    {
        _employers = employers;
    }

    /// <inheritdoc />
    public string Kind => PayrollConstants.EmployerPartyKind;

    /// <inheritdoc />
    public async Task<IReadOnlyList<PartyOption>> SearchAsync(string query, int count, CancellationToken cancellationToken = default)
    {
        var search = query?.Trim();

        return [.. (await _employers.ListAsync(cancellationToken))
            .Where(employer => string.IsNullOrEmpty(search) || employer.Name.Contains(search, StringComparison.OrdinalIgnoreCase))
            .Take(count)
            .Select(employer => new PartyOption(employer.ItemId, employer.Name))];
    }

    /// <inheritdoc />
    public async Task<IReadOnlyDictionary<string, string>> GetNamesAsync(IReadOnlyCollection<string> ids, CancellationToken cancellationToken = default)
    {
        if (ids is null || ids.Count == 0)
        {
            return new Dictionary<string, string>();
        }

        return (await _employers.GetAsync([.. ids], cancellationToken)).ToDictionary(employer => employer.ItemId, employer => employer.Name, StringComparer.Ordinal);
    }
}

/// <summary>
/// Knows no employee until pay profiles answer: data limited to some employers is then empty, never too wide.
/// </summary>
public sealed class EmptyPayrollEmployeeDirectory : IPayrollEmployeeDirectory
{
    /// <inheritdoc />
    public Task<IReadOnlySet<string>> GetStaffMemberIdsAsync(IReadOnlyCollection<string> employerIds, CancellationToken cancellationToken = default)
        => Task.FromResult<IReadOnlySet<string>>(new HashSet<string>(StringComparer.Ordinal));
}
