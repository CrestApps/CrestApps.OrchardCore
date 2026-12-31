using System.Globalization;
using CrestApps.OrchardCore.Payments;
using CrestApps.OrchardCore.Payroll.Core.Services;
using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.Payroll.Services;
using CrestApps.OrchardCore.Staff.Models;
using CrestApps.OrchardCore.Taxation.Core.Services;
using CrestApps.OrchardCore.Taxation.Models;
using CrestApps.OrchardCore.Taxation.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Options;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.Payroll.Core.Calculation;

/// <summary>
/// Taxes: the regular and supplemental wages of each tax category from the treatment matrix, worked out by the income
/// tax provider the settings name (or the only one there is). The statement is mapped to Taxation's neutral request and
/// the result back to tax lines. A contractor has nothing withheld unless contractor withholding applies.
/// </summary>
public sealed class TaxesPayCalculationStep : IPayCalculationStep
{
    // The week of a salaried person whose contract names no hours.
    private const decimal FullTimeHoursPerWeek = 40m;

    private readonly IEnumerable<IIncomeTaxProvider> _providers;
    private readonly IncomeTaxCategoryOptions _categories;
    private readonly IncomeTaxCoverageOptions _coverage;
    private readonly IServiceProvider _services;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="TaxesPayCalculationStep"/> class.
    /// </summary>
    /// <param name="providers">The income tax providers.</param>
    /// <param name="categories">The tax categories.</param>
    /// <param name="services">The services, for the settings when there are any.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    /// <param name="coverage">The taxes the country packs that are on ship rules for, or <see langword="null"/>.</param>
    public TaxesPayCalculationStep(IEnumerable<IIncomeTaxProvider> providers, IOptions<IncomeTaxCategoryOptions> categories, IServiceProvider services, IStringLocalizer<TaxesPayCalculationStep> stringLocalizer, IOptions<IncomeTaxCoverageOptions> coverage = null)
    {
        _providers = providers;
        _categories = categories.Value;
        _coverage = coverage?.Value ?? new IncomeTaxCoverageOptions();
        _services = services;
        S = stringLocalizer;
    }

    /// <inheritdoc />
    public int Order => PayCalculationOrder.Taxes;

    /// <inheritdoc />
    public async Task ExecuteAsync(PayCalculationContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        // A contractor has nothing withheld, unless contractor withholding applies.
        if (context.Profile?.WorkerType == PayWorkerType.Contractor && !WithholdsOnContractor(context.Profile))
        {
            return;
        }

        var provider = await ProviderAsync();

        if (provider is null)
        {
            AddNoProvider(context);

            return;
        }

        WarnUnregistered(context);

        var request = Request(context);
        var result = await provider.CalculateAsync(request, cancellationToken);

        // A tax that applied and came to nothing is kept: a form reports the wages it was on (IsRecordOnly).
        foreach (var tax in result.Lines.Where(tax => tax.Amount != 0 || tax.SubjectIncome != 0 || tax.TaxableIncome != 0))
        {
            context.Lines.Add(new PayStatementLine
            {
                Type = PayLineType.Tax,
                TaxCode = tax.TaxCode,
                TaxCategory = tax.Category,
                Description = tax.Name,
                Jurisdiction = tax.Jurisdiction,
                RemittedTo = string.IsNullOrEmpty(tax.CollectedBy) || string.Equals(tax.CollectedBy, tax.Jurisdiction, StringComparison.OrdinalIgnoreCase) ? null : tax.CollectedBy,
                Payer = tax.Payer == IncomeTaxPayer.Employer ? PayLinePayer.Employer : PayLinePayer.Employee,
                TaxableWages = context.Round(tax.TaxableIncome),
                SubjectWages = context.Round(tax.SubjectIncome == 0 ? tax.TaxableIncome : tax.SubjectIncome),
                FlatWages = tax.FlatIncome > 0 ? context.Round(tax.FlatIncome) : null,
                LocalCode = tax.LocalCode,
                Amount = context.Round(tax.Amount),
            });
        }

        context.Warnings.AddRange(result.Warnings);
        AddProblems(context, result.Problems);
    }

    /// <inheritdoc />
    /// <remarks>Asks the provider without the amounts of the pay, so nothing is worked out again.</remarks>
    public async Task CheckAsync(PayCalculationContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        if (context.Profile?.WorkerType == PayWorkerType.Contractor && !WithholdsOnContractor(context.Profile))
        {
            return;
        }

        if (await ProviderAsync() is not { } provider)
        {
            AddNoProvider(context);

            return;
        }

        AddProblems(context, await provider.GetProblemsAsync(Request(context), cancellationToken));
    }

    // A tax that may be owed and wasn't calculated stops the pay, unless the employer recorded that it is calculated
    // elsewhere: then the run says so every time.
    private void AddProblems(PayCalculationContext context, IEnumerable<IncomeTaxProblem> problems)
    {
        foreach (var problem in problems ?? [])
        {
            if (context.Employer?.TaxExceptionOn(problem.Jurisdiction, problem.TaxCode, context.PayDate) is { } exception)
            {
                var warning = S["{0} is recorded as calculated elsewhere until {1} ({2}): it isn't in this pay.", exception.TaxCode ?? exception.Jurisdiction, exception.LastDay.ToString("d", CultureInfo.CurrentCulture), exception.Reason].Value;

                if (!context.Warnings.Contains(warning))
                {
                    context.Warnings.Add(warning);
                }

                continue;
            }

            context.Blockers.Add(new PayBlocker(problem.Code, problem.Message, problem.TaxCode, problem.Jurisdiction));
        }
    }

    // With no provider, only an employer registered where a country pack ships rules is known to owe taxes.
    private void AddNoProvider(PayCalculationContext context)
    {
        string message = S["No tax provider is set up, or several are on and Payroll's settings name none: no taxes were withheld."];
        var covered = (context.Employer?.Registrations ?? [])
            .Select(registration => registration.Jurisdiction)
            .Where(jurisdiction => !string.IsNullOrEmpty(jurisdiction) && _coverage.Covers(jurisdiction))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Order(StringComparer.Ordinal)
            .ToList();

        if (covered.Count == 0)
        {
            context.Warnings.Add(message);

            return;
        }

        AddProblems(context, covered.Select(jurisdiction => new IncomeTaxProblem(IncomeTaxProblemCodes.NoProvider, null, jurisdiction, message)));
    }

    // The employer's registrations say which taxes are calculated: with none, there are none to calculate.
    private void WarnUnregistered(PayCalculationContext context)
    {
        if (context.Employer is { } employer
            && context.Profile?.WorkerType != PayWorkerType.Contractor
            && !(employer.Registrations ?? []).Any(registration => !string.IsNullOrWhiteSpace(registration.Jurisdiction)))
        {
            context.Warnings.Add(S["The employer has no tax registration, so no tax was calculated. Add the jurisdictions it is registered in on its page."]);
        }
    }

    /// <summary>
    /// Builds the income tax request of a calculation: the employer's registrations, the person's jurisdictions and
    /// elections, wages per category split into regular and supplemental, and what each tax came to earlier.
    /// </summary>
    /// <param name="context">The calculation.</param>
    /// <returns>The request.</returns>
    public IncomeTaxRequest Request(PayCalculationContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        // The employer's match of a deduction carries the deduction's code: it is not the deduction, and never lowers wages.
        var amounts = context.Lines
            .Where(line => line.Type != PayLineType.Tax && context.Code(line.PayCodeId) is not null)
            .Where(line => !(line.Type == PayLineType.EmployerContribution && context.Code(line.PayCodeId).Class == PayCodeClass.Deduction))
            .Select(line => (Line: line, Code: context.Code(line.PayCodeId)))
            .ToList();
        var regular = amounts.Where(pair => !pair.Code.GetPayrollSettings().Supplemental).Select(pair => new PayCodeAmount(pair.Code, pair.Line.Amount)).ToList();
        var supplemental = amounts.Where(pair => pair.Code.GetPayrollSettings().Supplemental && pair.Code.Class != PayCodeClass.Deduction).Select(pair => new PayCodeAmount(pair.Code, pair.Line.Amount)).ToList();

        // What was paid earlier in the year, from the pay codes' totals, for taxes that start above a threshold.
        var codePrefix = PayAccumulators.CodeKey(string.Empty);
        var year = context.Accumulators.Totals
            .Where(pair => pair.Key.StartsWith(codePrefix, StringComparison.Ordinal))
            .Select(pair => (Code: context.Code(pair.Key[codePrefix.Length..]), pair.Value.Year))
            .Where(pair => pair.Code is not null && pair.Year != 0)
            .ToList();

        // A category alone, and with each jurisdiction one of the codes counts differently in (IncomeTax@US-PA).
        var categories = _categories.Categories.Select(category => category.Name)
            .Concat(amounts.Select(pair => pair.Code).Concat(year.Select(pair => pair.Code)).SelectMany(code => code.TreatmentKeys()))
            .Distinct(StringComparer.Ordinal)
            .ToList();
        var request = new IncomeTaxRequest
        {
            PayerId = context.Employer?.ItemId,
            RegisteredJurisdictions = [.. (context.Employer?.Registrations ?? [])
                .Select(registration => registration.Jurisdiction)
                .Where(jurisdiction => !string.IsNullOrEmpty(jurisdiction))
                .Distinct(StringComparer.OrdinalIgnoreCase)],
            Registrations = [.. (context.Employer?.Registrations ?? [])
                .Where(registration => !string.IsNullOrEmpty(registration.Jurisdiction))
                .Select(registration => new IncomeTaxRegistration
                {
                    Jurisdiction = registration.Jurisdiction,
                    AccountId = registration.AccountId,
                    Categories = [.. registration.Categories ?? []],
                })],
            PayerValues = PayerValuesOf(context),
            EarnerId = context.Profile?.StaffMemberId,
            IncomeKind = context.Profile?.WorkerType == PayWorkerType.Contractor ? IncomeKind.Contractor : IncomeKind.Employment,
            ContractorWithholding = context.Profile is { WorkerType: PayWorkerType.Contractor } profile && WithholdsOnContractor(profile),
            HomeJurisdictions = context.HomeJurisdictions,
            WorkJurisdictions = context.WorkJurisdictions,
            Places = PlacesOf(context),
            Hours = HoursOf(context),
            UnemploymentJurisdiction = UnemploymentStateOf(context),
            ExemptPrograms = [.. context.Profile?.ExemptPrograms ?? []],
            PayerFacts = FactsOf(context.Employer, context.PayDate),
            PaymentThresholdReached = context.Profile?.WithholdFromFirstPayment == true,
            PayDate = context.PayDate,
            NextPayDate = NextPayDateOf(context),
            PeriodsPerYear = PayCalculator.PeriodsPerYear(context.Schedule?.Frequency ?? PayFrequency.Biweekly),
            SupplementalMethod = context.SupplementalMethod == PayrollSupplementalMethod.Flat ? SupplementalWithholdingMethod.Flat : SupplementalWithholdingMethod.Aggregate,
            Currency = context.Currency,
            Elections = [.. (context.Profile?.Elections ?? [])
                .Select(election => election.Jurisdiction)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .Select(jurisdiction => context.Profile.ElectionOn(jurisdiction, context.PayDate))
                .Where(election => election is not null)
                .Select(election => new IncomeTaxElection
                {
                    Jurisdiction = election.Jurisdiction,
                    EffectiveFrom = election.EffectiveFrom,
                    Values = new Dictionary<string, string>(election.Values ?? [], StringComparer.Ordinal),
                })],
        };

        // What each tax was worked out on and came to earlier, from the accumulators, for wage bases and maximums.
        var taxPrefix = PayAccumulators.TaxKey(string.Empty);

        foreach (var (key, totals) in context.Accumulators.Totals.Where(pair => pair.Key.StartsWith(taxPrefix, StringComparison.Ordinal)))
        {
            request.TaxesToDate[key[taxPrefix.Length..]] = new IncomeTaxToDate
            {
                YearTaxableIncome = totals.YearTaxableWages,
                YearTax = totals.Year,
                QuarterTax = totals.Quarter,
                MonthTax = totals.Month,
                MonthTaxableIncome = totals.MonthTaxableWages,
                PeriodTaxableIncome = totals.PeriodTaxableWages,
                PeriodTax = totals.Period,
                PeriodFlatIncome = totals.PeriodFlatWages,
            };
        }

        var yearRegular = year.Where(pair => !pair.Code.GetPayrollSettings().Supplemental).Select(pair => new PayCodeAmount(pair.Code, pair.Year)).ToList();
        var yearSupplemental = year.Where(pair => pair.Code.GetPayrollSettings().Supplemental && pair.Code.Class != PayCodeClass.Deduction).Select(pair => new PayCodeAmount(pair.Code, pair.Year)).ToList();

        // Deductions taken before tax lower regular wages first; what regular wages can't absorb lowers supplemental ones.
        foreach (var category in categories)
        {
            var net = PayCodeTaxMatrix.NetWagesFor(category, regular);
            var yearNet = PayCodeTaxMatrix.NetWagesFor(category, yearRegular);

            request.Income[category] = Math.Max(0, net);
            request.SupplementalIncome[category] = Math.Max(0, PayCodeTaxMatrix.WagesFor(category, supplemental) + Math.Min(0, net));
            request.YearSupplementalIncome[category] = Math.Max(0, PayCodeTaxMatrix.WagesFor(category, yearSupplemental) + Math.Min(0, yearNet));
            request.YearIncome[category] = Math.Max(0, yearNet) + request.YearSupplementalIncome[category];
        }

        // The kinds of supplemental pay a state may tax at a rate of their own (a bonus, a commission).
        foreach (var kind in supplemental.Where(amount => !string.IsNullOrEmpty(amount.Code.Kind)).GroupBy(amount => amount.Code.Kind, StringComparer.OrdinalIgnoreCase))
        {
            request.SupplementalIncomeByKind[kind.Key] = categories.ToDictionary(category => category, category => PayCodeTaxMatrix.WagesFor(category, kind), StringComparer.Ordinal);
        }

        // A bonus paid alone with a period of regular pay that is known took no extra withholding: it is for the regular one.
        request.EarlierPayWasSupplemental = EarlierPayWasSupplemental(context);
        request.ExtraWithholdingLeft = request.EarlierPayWasSupplemental && RegularPerPeriod(context, categories).Values.Any(amount => amount > 0);

        // A payment with no regular earnings of its own (a bonus paid alone) carries a period of the person's regular
        // pay, which the bonus method and the aggregate method add it to.
        if (supplemental.Any(amount => amount.Amount > 0) && !regular.Any(amount => amount.Code.Class == PayCodeClass.Earning && amount.Amount > 0))
        {
            foreach (var (category, amount) in RegularPerPeriod(context, categories))
            {
                request.RegularIncomePerPeriod[category] = amount;
            }
        }

        return request;
    }

    /// <summary>
    /// Gets a period of a person's regular pay, by tax category: the regular earnings of their latest earlier statement
    /// that has any, else their salary over the periods of a year.
    /// </summary>
    /// <param name="context">The calculation.</param>
    /// <param name="categories">The tax categories.</param>
    /// <returns>The pay of each category.</returns>
    public static IReadOnlyDictionary<string, decimal> RegularPerPeriod(PayCalculationContext context, IEnumerable<string> categories)
    {
        ArgumentNullException.ThrowIfNull(context);

        var result = new Dictionary<string, decimal>(StringComparer.Ordinal);
        var latest = context.History
            .Where(statement => statement.VoidOf is null && string.IsNullOrEmpty(statement.VoidedBy) && statement.PayDate <= context.PayDate)
            .OrderByDescending(statement => statement.PayDate)
            .Select(statement => statement.Lines
                .Where(line => line.Type != PayLineType.Tax && string.IsNullOrEmpty(line.RetroFor) && context.Code(line.PayCodeId) is { } code && !code.GetPayrollSettings().Supplemental)
                .Where(line => !(line.Type == PayLineType.EmployerContribution && context.Code(line.PayCodeId).Class == PayCodeClass.Deduction))
                .Select(line => new PayCodeAmount(context.Code(line.PayCodeId), line.Amount))
                .ToList())
            .FirstOrDefault(amounts => amounts.Any(amount => amount.Code.Class == PayCodeClass.Earning && amount.Amount > 0));

        if (latest is not null)
        {
            foreach (var category in categories)
            {
                result[category] = Math.Max(0, PayCodeTaxMatrix.NetWagesFor(category, latest));
            }

            return result;
        }

        if (context.Pay?.SalaryOn(context.PayDate) is { } salary && salary > 0)
        {
            var periods = context.SalaryPeriods ?? PayCalculator.PeriodsPerYear(context.Schedule?.Frequency ?? PayFrequency.Biweekly);

            foreach (var category in categories)
            {
                result[category] = Math.Round(salary / Math.Max(1, periods), 2, MidpointRounding.AwayFromZero);
            }
        }

        return result;
    }

    // Where the period was worked, when some of it was at another place than the person's own work site: each place's part of
    // the pay is its part of the hours, leave included, and hours that name no site are the person's own site's. A salary
    // with fewer hours logged than the person's contract has was earned at their own site for the rest.
    private static List<IncomeTaxPlace> PlacesOf(PayCalculationContext context)
    {
        var lines = context.Lines
            .Where(line => line.Type == PayLineType.Earning && line.Hours is > 0 && string.IsNullOrEmpty(line.RetroFor) && context.Code(line.PayCodeId) is { PremiumPerHour: not > 0 })
            .Select(line => (Site: line.Allocation?.SiteTeamId, Hours: line.Hours.Value, Worked: context.Code(line.PayCodeId).GetPayrollSettings().CountsAsHoursWorked ? line.Hours.Value : 0m))
            .ToList();

        if (IsSalaried(context))
        {
            lines.AddRange(UnpricedHoursOf(context).Select(input => (Site: input.Allocation?.SiteTeamId, Hours: input.Hours.Value, Worked: input.Hours.Value)));
        }

        if (lines.Count > 0 && IsSalaried(context))
        {
            var periods = context.SalaryPeriods ?? PayCalculator.PeriodsPerYear(context.Schedule?.Frequency ?? PayFrequency.Biweekly);
            var unlogged = ((context.ContractedHoursPerWeek ?? FullTimeHoursPerWeek) * 52m / Math.Max(1, periods)) - lines.Sum(line => line.Hours);

            if (unlogged > 0)
            {
                lines.Add((null, unlogged, 0m));
            }
        }

        var places = lines
            .Select(line => (Jurisdictions: line.Site is not null && context.SiteJurisdictions.TryGetValue(line.Site, out var found) ? found : context.WorkJurisdictions, line.Hours, line.Worked))
            .GroupBy(line => string.Join('|', line.Jurisdictions), StringComparer.OrdinalIgnoreCase)
            .Select(group => (group.First().Jurisdictions, Hours: group.Sum(line => line.Hours), Worked: group.Sum(line => line.Worked)))
            .ToList();
        var total = places.Sum(place => place.Hours);

        return places.Count == 0 || (places.Count == 1 && places[0].Jurisdictions.SequenceEqual(context.WorkJurisdictions, StringComparer.OrdinalIgnoreCase))
            ? []
            : [.. places.Select(place => new IncomeTaxPlace { Jurisdictions = [.. place.Jurisdictions], Hours = place.Worked, Share = place.Hours / total })];
    }

    // Hours a salaried person logged that have no rate of their own: the salary pays them, so they have no line.
    private static IEnumerable<PayInput> UnpricedHoursOf(PayCalculationContext context)
        => context.Inputs.Where(input => input.TaxAdjustment is null
            && input.Hours is > 0
            && context.Code(input.PayCodeId) is { Class: PayCodeClass.Earning, PremiumPerHour: not > 0 } code
            && code.GetPayrollSettings().CountsAsHoursWorked
            && PayInputAmount.Of(input, code, input.Rate ?? context.Pay?.RateOn(input.Date ?? context.PeriodEnd)) is null);

    // Whether the pay has the salary of its period.
    private static bool IsSalaried(PayCalculationContext context)
        => context.Lines.Any(line => line.Type == PayLineType.Earning && line.Amount > 0 && string.IsNullOrEmpty(line.RetroFor) && context.Code(line.PayCodeId)?.Kind == PayCodeKinds.Salary);

    // The next pay date of the person's schedule after this one.
    private static DateOnly? NextPayDateOf(PayCalculationContext context)
    {
        if (context.Schedule is not { } schedule)
        {
            return null;
        }

        var day = context.PeriodEnd.AddDays(1);

        // A period may be paid on the same day as the one before it, when days off move its pay date.
        for (var tries = 0; tries < 3; tries++)
        {
            var (_, end) = schedule.PeriodOn(day);
            var date = schedule.PayDateFor(end);

            if (date > context.PayDate)
            {
                return date;
            }

            day = end.AddDays(1);
        }

        return null;
    }

    // Whether the period had earlier payments, all of only supplemental pay.
    private static bool EarlierPayWasSupplemental(PayCalculationContext context)
    {
        var prefix = PayAccumulators.CodeKey(string.Empty);
        var earlier = context.Accumulators.Totals
            .Where(pair => pair.Value.Period > 0 && pair.Key.StartsWith(prefix, StringComparison.Ordinal))
            .Select(pair => context.Code(pair.Key[prefix.Length..]))
            .Where(code => code is { Class: PayCodeClass.Earning })
            .ToList();

        return earlier.Count > 0 && earlier.TrueForAll(code => code.GetPayrollSettings().Supplemental);
    }

    // One state insures a person's work: the one on the profile, else the state they work in. Elsewhere than in the United
    // States a rule says itself where it applies.
    private static string UnemploymentStateOf(PayCalculationContext context)
        => string.IsNullOrEmpty(context.Profile?.UnemploymentJurisdiction)
            ? context.WorkJurisdictions.Where(jurisdiction => jurisdiction?.StartsWith("US-", StringComparison.OrdinalIgnoreCase) == true).Select(jurisdiction => string.Join('-', jurisdiction.Split('-').Take(2)).ToUpperInvariant()).FirstOrDefault()
            : context.Profile.UnemploymentJurisdiction;

    // The hours worked, for taxes on hours: those of the hour codes (not paid leave); null when the pay has none, so a rule
    // that needs them says so.
    private static decimal? HoursOf(PayCalculationContext context)
    {
        var hours = context.Lines
            .Where(line => line.Type == PayLineType.Earning && line.Hours is > 0 && string.IsNullOrEmpty(line.RetroFor) && context.Code(line.PayCodeId) is { } code && code.GetPayrollSettings().CountsAsHoursWorked)
            .Sum(line => line.Hours.Value);

        return hours > 0 ? hours : null;
    }

    // The rates under Assigned rates, then what a country pack works out for a tax without one.
    private List<IncomeTaxPayerValue> PayerValuesOf(PayCalculationContext context)
    {
        var values = EmployerTaxValues.On(context.Employer, context.PayDate);

        if (context.Employer is null)
        {
            return values;
        }

        foreach (var value in _services.GetServices<IEmployerTaxValueProvider>().SelectMany(provider => provider.List(context.Employer, context.PayDate)))
        {
            if (!values.Exists(existing => string.Equals(existing.TaxCode, value.TaxCode, StringComparison.OrdinalIgnoreCase)))
            {
                values.Add(value);
            }
        }

        return values;
    }

    private static IncomeTaxPayerFacts FactsOf(Employer employer, DateOnly payDate)
    {
        var facts = new IncomeTaxPayerFacts
        {
            PrivatePlans = [.. (employer?.PrivatePlans ?? []).Where(plan => plan.EffectiveFrom <= payDate && !(plan.EffectiveTo < payDate) && !string.IsNullOrEmpty(plan.Program)).Select(plan => plan.Program).Distinct(StringComparer.OrdinalIgnoreCase)],
        };

        foreach (var count in (employer?.Headcounts ?? []).Where(count => count.EffectiveFrom <= payDate && !string.IsNullOrEmpty(count.Jurisdiction)).OrderBy(count => count.EffectiveFrom))
        {
            facts.Employees[count.Jurisdiction] = count.Employees;
        }

        return facts;
    }

    // A contractor is withheld on when the profile says so or no tax id is on file.
    private static bool WithholdsOnContractor(EmployeePayProfile profile)
        => profile.BackupWithholding || profile.TaxId is not { HasValue: true };

    private async Task<IIncomeTaxProvider> ProviderAsync()
    {
        var name = _services.GetService(typeof(ISiteService)) is ISiteService site
            ? (await site.GetSettingsAsync<PayrollSettings>())?.TaxProvider
            : null;

        return ChooseProvider(_providers, name);
    }

    /// <summary>
    /// Chooses the tax provider: the one the settings name; with none named, the only provider, or else the only one
    /// besides the built-in income tax rules (a tax engine someone turned on is the one meant); otherwise none, and the
    /// settings must name one.
    /// </summary>
    /// <param name="providers">The providers.</param>
    /// <param name="name">The name in the settings, or <see langword="null"/>.</param>
    /// <returns>The provider, or <see langword="null"/>.</returns>
    public static IIncomeTaxProvider ChooseProvider(IEnumerable<IIncomeTaxProvider> providers, string name)
    {
        ArgumentNullException.ThrowIfNull(providers);

        var all = providers.ToList();

        if (!string.IsNullOrEmpty(name))
        {
            return all.FirstOrDefault(provider => provider.Name == name);
        }

        if (all.Count == 1)
        {
            return all[0];
        }

        var others = all.Where(provider => provider.Name != IncomeTaxRulesProvider.ProviderName).ToList();

        return others.Count == 1 ? others[0] : null;
    }
}
