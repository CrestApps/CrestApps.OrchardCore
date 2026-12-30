using System.ComponentModel.DataAnnotations;
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using CrestApps.Core.Data.YesSql.Indexes;
using CrestApps.Core.Handlers;
using CrestApps.Core.Models;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Core.Deployments;
using CrestApps.OrchardCore.Taxation.Models;
using CrestApps.OrchardCore.Taxation.Services;
using CrestApps.OrchardCore.YesSql.Core.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using OrchardCore.Localization;
using OrchardCore.Modules;
using YesSql.Indexes;
using YesSql.Sql;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.Taxation.Core.Services;

/// <summary>
/// Indexes income tax rules.
/// </summary>
public sealed class IncomeTaxRuleIndex : CatalogItemIndex
{
    /// <summary>Gets or sets the tax's code.</summary>
    public string TaxCode { get; set; }

    /// <summary>Gets or sets the jurisdiction.</summary>
    public string Jurisdiction { get; set; }

    /// <summary>Gets or sets the name.</summary>
    public string Name { get; set; }
}

/// <summary>
/// Maps income tax rules to <see cref="IncomeTaxRuleIndex"/> rows.
/// </summary>
public sealed class IncomeTaxRuleIndexProvider : IndexProvider<IncomeTaxRule>
{
    /// <summary>
    /// Initializes a new instance of the <see cref="IncomeTaxRuleIndexProvider"/> class.
    /// </summary>
    public IncomeTaxRuleIndexProvider()
    {
        CollectionName = TaxationConstants.IncomeTaxCollectionName;
    }

    /// <inheritdoc />
    public override void Describe(DescribeContext<IncomeTaxRule> context)
    {
        context
            .For<IncomeTaxRuleIndex>()
            .ExclusiveToDocumentType()
            .SingleRecordPerDocument()
            .Map(rule => new IncomeTaxRuleIndex
            {
                ItemId = rule.ItemId,
                TaxCode = rule.TaxCode,
                Jurisdiction = rule.Jurisdiction,
                Name = rule.Name,
            });
    }
}

/// <summary>
/// Creates the table of income tax rules.
/// </summary>
public static class IncomeTaxRuleIndexSchema
{
    /// <summary>
    /// Creates the table.
    /// </summary>
    /// <param name="schemaBuilder">The schema builder.</param>
    /// <returns>A task.</returns>
    public static async Task CreateAsync(ISchemaBuilder schemaBuilder)
    {
        ArgumentNullException.ThrowIfNull(schemaBuilder);

        await schemaBuilder.CreateMapIndexTableAsync<IncomeTaxRuleIndex>(table => table
            .Column<string>("ItemId", column => column.WithLength(26))
            .Column<string>("TaxCode", column => column.Nullable().WithLength(50))
            .Column<string>("Jurisdiction", column => column.Nullable().WithLength(50))
            .Column<string>("Name", column => column.Nullable().WithLength(255)),
            collection: TaxationConstants.IncomeTaxCollectionName);

        await schemaBuilder.AlterIndexTableAsync<IncomeTaxRuleIndex>(table => table
            .CreateIndex("IDX_IncomeTaxRuleIndex_ItemId", "ItemId", "DocumentId"),
            collection: TaxationConstants.IncomeTaxCollectionName);
    }
}

/// <summary>
/// Stores income tax rules in the Income Tax collection.
/// </summary>
public sealed class IncomeTaxRuleStore : DocumentCatalog<IncomeTaxRule, IncomeTaxRuleIndex>
{
    /// <summary>
    /// Initializes a new instance of the <see cref="IncomeTaxRuleStore"/> class.
    /// </summary>
    /// <param name="session">The session.</param>
    public IncomeTaxRuleStore(ISession session)
        : base(session)
    {
        CollectionName = TaxationConstants.IncomeTaxCollectionName;
    }
}

/// <summary>
/// The default <see cref="IIncomeTaxRuleManager"/>.
/// </summary>
public sealed class IncomeTaxRuleManager : CatalogManager<IncomeTaxRule>, IIncomeTaxRuleManager
{
    private readonly IncomeTaxRuleStore _store;

    /// <summary>
    /// Initializes a new instance of the <see cref="IncomeTaxRuleManager"/> class.
    /// </summary>
    /// <param name="store">The store.</param>
    /// <param name="handlers">The handlers.</param>
    /// <param name="logger">The logger.</param>
    public IncomeTaxRuleManager(IncomeTaxRuleStore store, IEnumerable<ICatalogEntryHandler<IncomeTaxRule>> handlers, ILogger<CatalogManager<IncomeTaxRule>> logger)
        : base(store, handlers, logger)
    {
        _store = store;
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<IncomeTaxRule>> ListAsync(CancellationToken cancellationToken = default)
        => [.. await _store.GetAllAsync(cancellationToken)];
}

/// <summary>
/// Tells the modules that listen that an income tax rule was added or changed.
/// </summary>
public sealed class IncomeTaxRuleObserversHandler : CatalogEntryHandlerBase<IncomeTaxRule>
{
    private readonly IServiceProvider _services;

    /// <summary>
    /// Initializes a new instance of the <see cref="IncomeTaxRuleObserversHandler"/> class.
    /// </summary>
    /// <param name="services">The services: an observer can use the rule manager, which has this handler, so observers
    /// are resolved when a rule is saved.</param>
    public IncomeTaxRuleObserversHandler(IServiceProvider services)
    {
        _services = services;
    }

    /// <inheritdoc />
    public override Task CreatedAsync(CreatedContext<IncomeTaxRule> context, CancellationToken cancellationToken = default)
        => TellAsync(context.Model, added: true, cancellationToken);

    /// <inheritdoc />
    public override Task UpdatedAsync(UpdatedContext<IncomeTaxRule> context, CancellationToken cancellationToken = default)
        => TellAsync(context.Model, added: false, cancellationToken);

    private async Task TellAsync(IncomeTaxRule rule, bool added, CancellationToken cancellationToken)
    {
        foreach (var observer in _services.GetServices<IIncomeTaxRuleObserver>())
        {
            await observer.SavedAsync(rule, added, cancellationToken);
        }
    }
}

/// <summary>
/// Stamps income tax rules and checks them: a code, a jurisdiction, a known method with what it needs, rates from 0 to
/// 100, amounts of zero or more, a share of another tax with its multiplier, and no two versions of one tax in effect
/// on the same day.
/// </summary>
public sealed class IncomeTaxRuleHandler : CatalogEntryHandlerBase<IncomeTaxRule>
{
    private readonly IClock _clock;
    private readonly IServiceProvider _services;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="IncomeTaxRuleHandler"/> class.
    /// </summary>
    /// <param name="clock">The clock.</param>
    /// <param name="services">The services, for the calculation methods and the other rules.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public IncomeTaxRuleHandler(IClock clock, IServiceProvider services, IStringLocalizer<IncomeTaxRuleHandler> stringLocalizer)
    {
        _clock = clock;
        _services = services;
        S = stringLocalizer;
    }

    /// <inheritdoc />
    public override Task InitializingAsync(InitializingContext<IncomeTaxRule> context, CancellationToken cancellationToken = default)
    {
        // A recipe or a deployment plan hands the values in; a page sets them itself and passes none.
        CatalogDeploymentSerializer.Populate(context.Model, context.Data);
        ReadLegacyPayerRate(context.Model, context.Data);
        Normalize(context.Model);
        EnsureSource(context.Model);
        KeepVerificationOnlyFrom(context.Model, context.Data);

        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public override Task InitializedAsync(InitializedContext<IncomeTaxRule> context, CancellationToken cancellationToken = default)
    {
        context.Model.CreatedUtc = _clock.UtcNow;

        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public override Task UpdatingAsync(UpdatingContext<IncomeTaxRule> context, CancellationToken cancellationToken = default)
    {
        CatalogDeploymentSerializer.Populate(context.Model, context.Data);
        ReadLegacyPayerRate(context.Model, context.Data);
        Normalize(context.Model);
        EnsureSource(context.Model);
        KeepVerificationOnlyFrom(context.Model, context.Data);

        // The shipped evidence is about the shipped figures: a page's change, which hands no values in, ends it.
        if (context.Data is null)
        {
            context.Model.Evidence = IncomeTaxEvidence.None;
        }

        context.Model.ModifiedUtc = _clock.UtcNow;

        return Task.CompletedTask;
    }

    // A recipe or deployment plan written before rules had PayerValue says RateFromRegistration instead.
    private static void ReadLegacyPayerRate(IncomeTaxRule rule, JsonNode data)
    {
        if (data is JsonObject values
            && !values.ContainsKey(nameof(IncomeTaxRule.PayerValue))
            && values.TryGetPropertyValue("RateFromRegistration", out var legacy)
            && legacy?.GetValueKind() == JsonValueKind.True)
        {
            rule.PayerValue = IncomeTaxPayerValueKinds.Rate;
        }
    }

    // A rule is checked as it is: any change clears the check, unless the values handed in carry one (the Verify action,
    // or a recipe or deployment plan of a rule checked where it was exported).
    private static void KeepVerificationOnlyFrom(IncomeTaxRule rule, JsonNode data)
    {
        if (data is JsonObject values && values.ContainsKey(nameof(IncomeTaxRule.VerifiedUtc)) && rule.VerifiedUtc is not null)
        {
            rule.VerifiedUtc = DateTime.SpecifyKind(rule.VerifiedUtc.Value, DateTimeKind.Utc);

            return;
        }

        rule.VerifiedBy = null;
        rule.VerifiedUtc = null;
        rule.VerificationSource = null;
    }

    // A rule saved or imported before rules had a source gets one from what it holds; a source with a method of its own
    // sets it, so a recipe can name the source alone.
    private void EnsureSource(IncomeTaxRule rule)
    {
        if (string.IsNullOrWhiteSpace(rule.Source))
        {
            rule.Source = IncomeTaxRuleSources.Infer(rule);
        }

        if (_services.GetService<IOptions<IncomeTaxRuleSourceOptions>>()?.Value.Sources.GetValueOrDefault(rule.Source) is not { } source)
        {
            // A source whose feature is off: its fields are unknown here, so the rule is kept as it is.
            return;
        }

        rule.Source = source.Name;

        if (source.Method is { } method)
        {
            rule.Method = method;
        }

        // The calculation reads every field whatever the source, so a field the source doesn't own is cleared; a share
        // of another tax is kept for validation to refuse, since dropping it would change the tax without a word.
        IncomeTaxRuleSources.ClearNotOwned(rule, source.Fields, nameof(IncomeTaxRule.ShareOfTaxCode));
    }

    /// <inheritdoc />
    public override Task LoadedAsync(LoadedContext<IncomeTaxRule> context, CancellationToken cancellationToken = default)
    {
        // A rule stored before rules had a source is read with one, for every editor and list.
        if (string.IsNullOrWhiteSpace(context.Model.Source))
        {
            context.Model.Source = IncomeTaxRuleSources.Infer(context.Model);
        }

        return Task.CompletedTask;
    }

    // Trims and upper-cases what a page, a recipe or a deployment plan typed.
    private static void Normalize(IncomeTaxRule rule)
    {
        rule.Name = rule.Name?.Trim();
        rule.TaxCode = rule.TaxCode?.Trim().ToUpperInvariant();
        rule.Jurisdiction = rule.Jurisdiction?.Trim().ToUpperInvariant();
        rule.CollectedBy = string.IsNullOrWhiteSpace(rule.CollectedBy) ? null : rule.CollectedBy.Trim().ToUpperInvariant();
        rule.ShareOfTaxCode = string.IsNullOrWhiteSpace(rule.ShareOfTaxCode) ? null : rule.ShareOfTaxCode.Trim().ToUpperInvariant();

        // A kind Taxation doesn't know is kept as typed, for validation to refuse.
        rule.PayerValue = string.IsNullOrWhiteSpace(rule.PayerValue) ? null : IncomeTaxPayerValueKinds.Find(rule.PayerValue) ?? rule.PayerValue.Trim();
        rule.ExceptJurisdictions = [.. (rule.ExceptJurisdictions ?? [])
            .Where(jurisdiction => !string.IsNullOrWhiteSpace(jurisdiction))
            .Select(jurisdiction => jurisdiction.Trim().ToUpperInvariant())
            .Distinct(StringComparer.Ordinal)];
        rule.IncomeKinds = [.. (rule.IncomeKinds ?? []).Distinct()];
        rule.ExclusiveGroup = string.IsNullOrWhiteSpace(rule.ExclusiveGroup) ? null : rule.ExclusiveGroup.Trim().ToUpperInvariant();
        rule.ElectionsFrom = string.IsNullOrWhiteSpace(rule.ElectionsFrom) ? null : rule.ElectionsFrom.Trim().ToUpperInvariant();
        rule.DeductedTaxCodes = Codes(rule.DeductedTaxCodes);
        rule.MaximumSharedWith = Codes(rule.MaximumSharedWith);
        rule.ThresholdIncomeOf = Codes(rule.ThresholdIncomeOf);

        static List<string> Codes(List<string> codes)
            => [.. (codes ?? [])
                .Where(code => !string.IsNullOrWhiteSpace(code))
                .Select(code => code.Trim().ToUpperInvariant())
                .Distinct(StringComparer.Ordinal)];
    }

    /// <inheritdoc />
    public override async Task ValidatingAsync(ValidatingContext<IncomeTaxRule> context, CancellationToken cancellationToken = default)
    {
        var rule = context.Model;

        Normalize(rule);

        if (string.IsNullOrEmpty(rule.Name))
        {
            context.Result.Fail(new ValidationResult(S["The name is required."], [nameof(IncomeTaxRule.Name)]));
        }

        if (string.IsNullOrEmpty(rule.TaxCode))
        {
            context.Result.Fail(new ValidationResult(S["The tax code is required."], [nameof(IncomeTaxRule.TaxCode)]));
        }

        if (string.IsNullOrEmpty(rule.Jurisdiction))
        {
            context.Result.Fail(new ValidationResult(S["The jurisdiction is required."], [nameof(IncomeTaxRule.Jurisdiction)]));
        }

        if (string.IsNullOrEmpty(rule.Category))
        {
            context.Result.Fail(new ValidationResult(S["Choose the tax category whose income is taxed."], [nameof(IncomeTaxRule.Category)]));
        }

        if (rule.ShareOfTaxCode is not null && !string.Equals(rule.Source, IncomeTaxRuleSources.ShareOfTax, StringComparison.OrdinalIgnoreCase))
        {
            context.Result.Fail(new ValidationResult(S["Only a share of another tax names another tax's code. Add it as a share of another tax."], [nameof(IncomeTaxRule.ShareOfTaxCode)]));
        }
        else if (string.Equals(rule.Source, IncomeTaxRuleSources.ShareOfTax, StringComparison.OrdinalIgnoreCase))
        {
            // A share takes another tax's amount; it needs no method of its own.
            if (rule.ShareOfTaxCode is null)
            {
                context.Result.Fail(new ValidationResult(S["Enter the code of the tax this is a share of."], [nameof(IncomeTaxRule.ShareOfTaxCode)]));
            }

            if (rule.ShareMultiplier is not > 0)
            {
                context.Result.Fail(new ValidationResult(S["A share of another tax needs a multiplier above zero."], [nameof(IncomeTaxRule.ShareMultiplier)]));
            }

            // Only when both codes are entered: two empty codes are already reported as missing.
            if (!string.IsNullOrEmpty(rule.ShareOfTaxCode) && !string.IsNullOrEmpty(rule.TaxCode) && string.Equals(rule.ShareOfTaxCode, rule.TaxCode, StringComparison.Ordinal))
            {
                context.Result.Fail(new ValidationResult(S["A tax can't be a share of itself."], [nameof(IncomeTaxRule.ShareOfTaxCode)]));
            }
        }
        else
        {
            ValidateMethod(context, rule);
        }

        ValidatePayerValue(context, rule);

        if (rule.Rate is < 0 or > 100 || rule.SupplementalRate is < 0 or > 100 || rule.SupplementalExcessRate is < 0 or > 100 || (rule.SupplementalRates ?? []).Values.Any(rate => rate is < 0 or > 100))
        {
            context.Result.Fail(new ValidationResult(S["A rate is a percent from 0 to 100."], [nameof(IncomeTaxRule.Rate)]));
        }

        if (rule.FixedAmount is < 0 || rule.WageBase is < 0 || rule.AllowanceAmount is < 0 || rule.ExemptionAllowance is < 0 || rule.WageThreshold is < 0 || rule.SupplementalExcessThreshold is < 0 || rule.YearlyExemption is < 0 || rule.YearlyMaximum is < 0
            || rule.MonthlyAmount is < 0 || rule.MonthlyThreshold is < 0 || rule.PaymentThreshold is < 0 || rule.WeeklyMaximum is < 0 || rule.HourlyAmount is < 0 || rule.QuarterlyAmount is < 0 || rule.NewPayerValue is < 0 || rule.MinimumEmployees is < 0 || rule.MaximumEmployees is < 0)
        {
            context.Result.Fail(new ValidationResult(S["An amount is zero or more."], [nameof(IncomeTaxRule.WageBase)]));
        }

        if (rule.EffectiveFrom == default)
        {
            context.Result.Fail(new ValidationResult(S["Give the first day the rule applies."], [nameof(IncomeTaxRule.EffectiveFrom)]));
        }

        if (rule.EffectiveTo is { } to && to < rule.EffectiveFrom)
        {
            context.Result.Fail(new ValidationResult(S["The last day is before the first day."], [nameof(IncomeTaxRule.EffectiveTo)]));
        }

        if (!string.IsNullOrEmpty(rule.TaxCode) && _services.GetService<IncomeTaxRuleStore>() is { } store)
        {
            var stored = await store.GetAllAsync(cancellationToken);

            if (FindCircle(rule, stored) is { } circle)
            {
                context.Result.Fail(new ValidationResult(S["{0} and {1} are each worked out from the other. Remove one of the two.", rule.TaxCode, circle], [nameof(IncomeTaxRule.DeductedTaxCodes)]));
            }

            var overlapping = stored.FirstOrDefault(other => other.ItemId != rule.ItemId
                && other.TaxCode == rule.TaxCode
                && other.Enabled && rule.Enabled
                && other.EffectiveFrom <= (rule.EffectiveTo ?? DateOnly.MaxValue)
                && rule.EffectiveFrom <= (other.EffectiveTo ?? DateOnly.MaxValue));

            if (overlapping is not null)
            {
                context.Result.Fail(new ValidationResult(S["Another version of {0} is in effect on some of the same days ({1}). Give it a last day first.", rule.TaxCode, overlapping.Name], [nameof(IncomeTaxRule.EffectiveFrom)]));
            }
        }
    }

    // The tax that reads this one while this one reads it, through any number of taxes in effect on the same days.
    private static string FindCircle(IncomeTaxRule rule, IEnumerable<IncomeTaxRule> stored)
    {
        static IEnumerable<string> Reads(IncomeTaxRule rule)
            => (rule.DeductedTaxCodes ?? []).Append(rule.ShareOfTaxCode).Where(code => !string.IsNullOrEmpty(code));

        var others = stored.Where(other => other.ItemId != rule.ItemId && other.Enabled
            && other.EffectiveFrom <= (rule.EffectiveTo ?? DateOnly.MaxValue)
            && rule.EffectiveFrom <= (other.EffectiveTo ?? DateOnly.MaxValue)).ToLookup(other => other.TaxCode ?? string.Empty, StringComparer.OrdinalIgnoreCase);
        var visited = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var pending = new Stack<string>(Reads(rule));

        while (pending.TryPop(out var code))
        {
            if (!visited.Add(code))
            {
                continue;
            }

            foreach (var read in others[code].SelectMany(Reads))
            {
                if (string.Equals(read, rule.TaxCode, StringComparison.OrdinalIgnoreCase))
                {
                    return code;
                }

                pending.Push(read);
            }
        }

        return null;
    }

    // Each payer's own value replaces one amount: the rate of a percentage rule, the amount for an hour or the multiplier
    // of a share. The part of the employee's tax a payer pays itself needs a tax the employee pays.
    private void ValidatePayerValue(ValidatingContext<IncomeTaxRule> context, IncomeTaxRule rule)
    {
        if (rule.PayerValue is null)
        {
            return;
        }

        var isShare = string.Equals(rule.Source, IncomeTaxRuleSources.ShareOfTax, StringComparison.OrdinalIgnoreCase);

        if (IncomeTaxPayerValueKinds.Find(rule.PayerValue) is not { } kind)
        {
            context.Result.Fail(new ValidationResult(S["Each payer's own value is a rate, a multiplier, an amount for each hour or the part of the employee's tax the payer pays."], [nameof(IncomeTaxRule.PayerValue)]));
        }
        else if (kind == IncomeTaxPayerValueKinds.Multiplier && !isShare)
        {
            context.Result.Fail(new ValidationResult(S["Only a share of another tax takes each payer's own multiplier."], [nameof(IncomeTaxRule.PayerValue)]));
        }
        else if (kind == IncomeTaxPayerValueKinds.PaidShare && (isShare || rule.Payer != IncomeTaxPayer.Employee))
        {
            context.Result.Fail(new ValidationResult(S["Only a tax the employee pays can be paid by the payer instead."], [nameof(IncomeTaxRule.PayerValue)]));
        }
        else if (kind == IncomeTaxPayerValueKinds.HourlyAmount && !string.Equals(rule.Source, IncomeTaxRuleSources.FixedAmount, StringComparison.OrdinalIgnoreCase))
        {
            context.Result.Fail(new ValidationResult(S["Only a rule of a fixed amount takes each payer's own amount for an hour."], [nameof(IncomeTaxRule.PayerValue)]));
        }
        else if (kind == IncomeTaxPayerValueKinds.Rate
            && (isShare || _services.GetService<ITaxCalculationMethodProvider>()?.GetMethod(rule.Method) is not { } method || !method.Inputs.HasFlag(TaxCalculationMethodInputs.Rate)))
        {
            context.Result.Fail(new ValidationResult(S["Only a rule worked out at a rate takes each payer's own rate."], [nameof(IncomeTaxRule.PayerValue)]));
        }
    }

    private void ValidateMethod(ValidatingContext<IncomeTaxRule> context, IncomeTaxRule rule)
    {
        var withholding = _services.GetServices<IIncomeTaxWithholdingMethod>().FirstOrDefault(candidate => string.Equals(candidate.Name, rule.Method, StringComparison.OrdinalIgnoreCase));
        var method = withholding is null ? _services.GetService<ITaxCalculationMethodProvider>()?.GetMethod(rule.Method) : null;

        if (withholding is not null)
        {
            foreach (var table in withholding.Tables.Where(table => table.Required && string.IsNullOrEmpty(rule.Tables?.GetValueOrDefault(table.Key))))
            {
                context.Result.Fail(new ValidationResult(S["The method needs the tax table {0}.", table.Label.Value], [nameof(IncomeTaxRule.Tables)]));
            }

            return;
        }

        if (method is null)
        {
            context.Result.Fail(new ValidationResult(S["Choose a calculation method."], [nameof(IncomeTaxRule.Method)]));

            return;
        }

        if (method.Inputs.HasFlag(TaxCalculationMethodInputs.Rate) && rule.Rate is null && rule.PayerValue != IncomeTaxPayerValueKinds.Rate)
        {
            context.Result.Fail(new ValidationResult(S["Enter the rate, or use the payer's own rate."], [nameof(IncomeTaxRule.Rate)]));
        }

        if (method.Inputs.HasFlag(TaxCalculationMethodInputs.FixedAmount) && rule.FixedAmount is null && rule.HourlyAmount is null && rule.QuarterlyAmount is null && rule.MonthlyAmount is null && !IncomeTaxLocalCodes.Has(rule) && rule.PayerValue != IncomeTaxPayerValueKinds.HourlyAmount)
        {
            context.Result.Fail(new ValidationResult(S["Enter the amount each pay, each hour, each month or each quarter."], [nameof(IncomeTaxRule.FixedAmount)]));
        }

        if (method.Inputs.HasFlag(TaxCalculationMethodInputs.TaxTable) && string.IsNullOrEmpty(rule.TaxTableId))
        {
            context.Result.Fail(new ValidationResult(S["Choose the tax table."], [nameof(IncomeTaxRule.TaxTableId)]));
        }
    }
}

/// <summary>
/// The built-in income tax provider: the income tax rules in effect on the pay date, worked out with Taxation's
/// calculation methods over its tax tables, or with a country pack's withholding method. A rule applies when the payer
/// is registered in the jurisdiction that collects it, it is for the kind of income, and, for a jurisdiction below a
/// country (with a dash, such as US-CA or CA-ON), the person is in it (home or work). A tax that may be owed and can't be
/// worked out (its rule ended, its table or the payer's rate is missing, where the person is isn't known, or a country
/// pack covers it and there is no rule) comes back as a problem. A rule never applies to a person in one of its excepted jurisdictions. Contributions
/// and flat taxes are worked out first, then withholding methods that give credits for them, then the shares of other
/// taxes (such as an employer's share), and the lines come back in jurisdiction and tax code order.
/// </summary>
public sealed class IncomeTaxRulesProvider : IIncomeTaxProvider
{
    /// <summary>
    /// The provider's stored name.
    /// </summary>
    // The stored name of the provider from before income tax rules moved to Taxation: kept so the tax provider
    // settings sites already saved still name this provider.
    public const string ProviderName = "TaxTables";

    private static readonly LocalizationSource _displayName = LocalizationSource.Create<IncomeTaxRulesProvider>("Income tax rules");

    // The election fields a rule's exemption allowance reads.
    private const string ExemptionsFieldName = "Exemptions";
    private const string ExemptFieldName = "Exempt";
    private const string ExtraWithholdingFieldName = "ExtraWithholding";

    private readonly IIncomeTaxRuleManager _rules;
    private readonly ITaxCalculationMethodProvider _methods;
    private readonly INamedCatalog<TaxTable> _tables;
    private readonly IEnumerable<IIncomeTaxWithholdingMethod> _withholdingMethods;
    private readonly IncomeTaxCoverageOptions _coverage;
    private readonly IncomeTaxElectionOptions _elections;
    private readonly IncomeTaxReciprocityOptions _reciprocity;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="IncomeTaxRulesProvider"/> class.
    /// </summary>
    /// <param name="rules">The rules.</param>
    /// <param name="methods">The calculation methods.</param>
    /// <param name="tables">The tax tables.</param>
    /// <param name="withholdingMethods">The withholding methods country packs add.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    /// <param name="coverage">The taxes the country packs that are on ship rules for, or <see langword="null"/>.</param>
    /// <param name="elections">The election forms, for claims that end by themselves, or <see langword="null"/>.</param>
    /// <param name="reciprocity">The agreements between states not to tax each other's residents, or <see langword="null"/>.</param>
    public IncomeTaxRulesProvider(
        IIncomeTaxRuleManager rules,
        ITaxCalculationMethodProvider methods,
        INamedCatalog<TaxTable> tables,
        IEnumerable<IIncomeTaxWithholdingMethod> withholdingMethods,
        IStringLocalizer<IncomeTaxRulesProvider> stringLocalizer,
        IOptions<IncomeTaxCoverageOptions> coverage = null,
        IOptions<IncomeTaxElectionOptions> elections = null,
        IOptions<IncomeTaxReciprocityOptions> reciprocity = null)
    {
        _rules = rules;
        _methods = methods;
        _tables = tables;
        _withholdingMethods = withholdingMethods;
        _coverage = coverage?.Value ?? new IncomeTaxCoverageOptions();
        _elections = elections?.Value ?? new IncomeTaxElectionOptions();
        _reciprocity = reciprocity?.Value ?? new IncomeTaxReciprocityOptions();
        S = stringLocalizer;
    }

    /// <inheritdoc />
    public string Name => ProviderName;

    /// <inheritdoc />
    [JsonIgnore]
    public LocalizationSource DisplayName => _displayName;

    /// <inheritdoc />
    /// <remarks>
    /// A rule reads an election when it uses elections or takes the exemptions an election claims (an exemption
    /// allowance), and it reads the election of the jurisdiction it names in <see cref="IncomeTaxRule.ElectionsFrom"/>, or
    /// else of its own. Only rules turned on and in effect on the day count.
    /// </remarks>
    public async Task<IReadOnlySet<string>> GetElectionJurisdictionsAsync(DateOnly date, CancellationToken cancellationToken = default)
    {
        var jurisdictions = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var rule in await _rules.ListAsync(cancellationToken))
        {
            if (rule.AppliesOn(date) && (rule.UsesElections || rule.ProratedByMonths || rule.ExemptionAllowance is not null))
            {
                var jurisdiction = string.IsNullOrWhiteSpace(rule.ElectionsFrom) ? rule.Jurisdiction : rule.ElectionsFrom;

                if (!string.IsNullOrWhiteSpace(jurisdiction))
                {
                    jurisdictions.Add(jurisdiction.Trim());
                }
            }
        }

        return jurisdictions;
    }

    /// <inheritdoc />
    public async Task<IncomeTaxResult> CalculateAsync(IncomeTaxRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var result = new IncomeTaxResult();

        request = EndExemptions(request, result);

        var all = await _rules.ListAsync(cancellationToken);
        var rules = await SelectAsync(all, request, result, cancellationToken);
        var lines = new List<(int Order, IncomeTaxLine Line)>();

        // Each tax after the ones it reads: contributions and flat taxes, the methods that give credits for them or deduct
        // them, the state a person lives in after the one they work in, then shares of other taxes.
        foreach (var index in InOrder(rules, request))
        {
            var rule = rules[index];
            var others = lines.ConvertAll(pair => pair.Line);
            var line = rule.ShareOfTaxCode is not null
                ? Share(rule, request, others, YearlyMaximum(rule, all, request))
                : await CalculateRuleAsync(rule, WithholdingMethod(rule), request, others, new YearLimits(OtherStatesWages(rule, all, request), YearlyMaximum(rule, all, request)), cancellationToken);

            if (line is not null)
            {
                lines.Add((index, line));

                if (PaidByPayer(rule, request, line) is { } paid)
                {
                    lines.Add((index, paid));
                }
            }
        }

        foreach (var (_, line) in lines.OrderBy(pair => pair.Order))
        {
            result.Lines.Add(line);
        }

        return result;
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<IncomeTaxProblem>> GetProblemsAsync(IncomeTaxRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var result = new IncomeTaxResult();

        await SelectAsync(await _rules.ListAsync(cancellationToken), request, result, cancellationToken);

        return [.. result.Problems];
    }

    // The rules a payment is worked out with, in order, and what keeps a tax that may be owed from being worked out.
    private async Task<List<IncomeTaxRule>> SelectAsync(IReadOnlyList<IncomeTaxRule> all, IncomeTaxRequest request, IncomeTaxResult result, CancellationToken cancellationToken)
    {
        // A contractor has only contractor withholding, and only when it applies.
        if (request.IncomeKind == IncomeKind.Contractor && !request.ContractorWithholding)
        {
            return [];
        }

        var registered = (request.RegisteredJurisdictions ?? [])
            .Concat((request.Registrations ?? []).Select(registration => registration?.Jurisdiction))
            .Where(jurisdiction => !string.IsNullOrEmpty(jurisdiction))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        var unplaced = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);

        // Whom each rule is for, whatever its dates: a rule that ended must leave a trace.
        var candidates = all.Where(rule => rule.Enabled && IsFor(rule, request, registered, unplaced)).ToList();
        var rules = candidates.Where(rule => rule.AppliesOn(request.PayDate)).ToList();

        // Before a group picks its winner, so a city's rule can't hide another one that ended.
        AddEnded(candidates, all, request, result);
        AddMissing(all, request, registered, unplaced, result);

        foreach (var place in unplaced)
        {
            result.Problems.Add(new IncomeTaxProblem(IncomeTaxProblemCodes.NoPlaceOfWork, null, place, place.Contains('-', StringComparison.Ordinal)
                ? S["The taxes of {0} were not calculated: neither the person's home address nor their place of work is known. Enter the home address on the pay profile or the jurisdictions of the work site.", place]
                : S["No place of work in {0} is known: its taxes that go by the place of work (such as a province of employment) were not calculated. Set the jurisdictions of the work site or the employer.", place]));
        }

        var selected = new List<IncomeTaxRule>();

        foreach (var rule in Exclusive(rules)
            .OrderBy(rule => rule.Jurisdiction, StringComparer.Ordinal)
            .ThenBy(rule => rule.TaxCode, StringComparer.Ordinal))
        {
            if (await UnableAsync(rule, request, cancellationToken) is { } problem)
            {
                result.Problems.Add(problem);
            }
            else
            {
                // A code that isn't in the list may be a place with no tax, or a slip: the pay goes on, and says so.
                if (!IncomeTaxLocalCodes.IsRequired(rule) && IncomeTaxLocalCodes.Has(rule) && IncomeTaxLocalCodes.Missing(rule, CertificateOf(rule, request)) is { Length: > 0 } unknown)
                {
                    result.Warnings.Add(S["{0} has no rate for the local code {1} on the person's certificate, so none was withheld. Check the code on the pay profile.", rule.Name, unknown]);
                }

                selected.Add(rule);
            }
        }

        return selected;
    }

    // Whether a rule is for the payer, the kind of income and the person, whatever its dates. A rule that would apply
    // but for not knowing where the person is adds its place to the unplaced ones.
    private bool IsFor(IncomeTaxRule rule, IncomeTaxRequest request, HashSet<string> registered, SortedSet<string> unplaced)
    {
        if (!registered.Contains(rule.CollectedBy ?? rule.Jurisdiction) || !rule.AppliesTo(request.IncomeKind) || !IsForPayer(rule, request))
        {
            return false;
        }

        // One state insures a person's work, whatever other states they live or work in.
        if (GoesByUnemploymentState(rule, request))
        {
            return string.Equals(StateOf(rule.Jurisdiction), StateOf(request.UnemploymentJurisdiction), StringComparison.OrdinalIgnoreCase);
        }

        if (IsReciprocal(rule, request))
        {
            return false;
        }

        var belowCountry = rule.Jurisdiction.Contains('-', StringComparison.Ordinal);

        // Where the person is, for this rule: where they work, when the rule goes by it (Canada's province of
        // employment), never where they live; with no place of work known, a rule below the country applies nowhere.
        HashSet<string> place;

        if (rule.ByPlaceOfWork)
        {
            place = PlaceOfWork(request, rule.Jurisdiction);

            // Someone known to work in another country only is not in this one.
            if (place is null && WorksOnlyElsewhere(request, rule.Jurisdiction))
            {
                return false;
            }

            // The tax of a district within a state, for someone with no work site: they work where they live.
            if (place is null && rule.Jurisdiction.Split('-').Length > 2 && request.HomeJurisdictions is { Count: > 0 } home)
            {
                place = home.ToHashSet(StringComparer.OrdinalIgnoreCase);
            }

            if (place is null && belowCountry)
            {
                unplaced.Add(rule.Jurisdiction.Split('-')[0]);

                return false;
            }

            place ??= [];
        }
        else
        {
            place = (request.HomeJurisdictions ?? []).Concat(WorkedIn(request)).ToHashSet(StringComparer.OrdinalIgnoreCase);

            // With neither a home nor a place of work, every state the payer is registered in would match.
            if (place.Count == 0 && belowCountry)
            {
                unplaced.Add(StateOf(rule.Jurisdiction));

                return false;
            }
        }

        return (!belowCountry || place.Contains(PlaceOf(rule)))
            && !(rule.ExceptJurisdictions ?? []).Any(place.Contains)
            && AppliesToResidency(rule, request);
    }

    // Where a rule applies. One rule of a state holds every county's or school district's rate: whoever lives or works in
    // the state may owe it, and the code on their certificate says at which rate.
    private static string PlaceOf(IncomeTaxRule rule)
        => IncomeTaxLocalCodes.Has(rule) ? StateOf(rule.Jurisdiction) : rule.Jurisdiction;

    // Everywhere the person works: their place of work, and the others the period's work was done in.
    private static IEnumerable<string> WorkedIn(IncomeTaxRequest request)
        => (request.WorkJurisdictions ?? []).Concat((request.Places ?? []).SelectMany(place => place?.Jurisdictions ?? []));

    // Whether a rule is for a payer of this size, without a private plan in its place, and a person not exempt from it. An
    // unknown size keeps the rule, for the calculation to say what is missing.
    private static bool IsForPayer(IncomeTaxRule rule, IncomeTaxRequest request)
    {
        var program = string.IsNullOrEmpty(rule.Program) ? rule.TaxCode : rule.Program;

        if ((request.PayerFacts?.PrivatePlans ?? []).Contains(program, StringComparer.OrdinalIgnoreCase)
            || (request.ExemptPrograms ?? []).Any(exempt => string.Equals(exempt, program, StringComparison.OrdinalIgnoreCase) || string.Equals(exempt, rule.TaxCode, StringComparison.OrdinalIgnoreCase)))
        {
            return false;
        }

        return request.PayerFacts?.EmployeesIn(rule.Jurisdiction) is not { } employees
            || (employees >= (rule.MinimumEmployees ?? 0) && employees <= (rule.MaximumEmployees ?? int.MaxValue));
    }

    // A state's unemployment insurance and the programs that follow its rules go by the state that insures the work, when
    // the caller knows it. Income tax and rules by place of work don't.
    private static bool GoesByUnemploymentState(IncomeTaxRule rule, IncomeTaxRequest request)
        => !string.IsNullOrEmpty(request.UnemploymentJurisdiction)
            && !rule.ByPlaceOfWork
            && rule.Jurisdiction.Contains('-', StringComparison.Ordinal)
            && string.Equals(rule.Jurisdiction.Split('-')[0], request.UnemploymentJurisdiction.Split('-')[0], StringComparison.OrdinalIgnoreCase)
            && !string.Equals(rule.Category, IncomeTaxCategories.IncomeTax, StringComparison.OrdinalIgnoreCase);

    // Whether the state a person works in leaves the tax to the state they live in: the two have an agreement and the
    // person's certificate of nonresidence is on file.
    private bool IsReciprocal(IncomeTaxRule rule, IncomeTaxRequest request)
    {
        if (!string.Equals(rule.Category, IncomeTaxCategories.IncomeTax, StringComparison.OrdinalIgnoreCase)
            || rule.Jurisdiction.Split('-').Length != 2
            || (request.HomeJurisdictions ?? []).Contains(rule.Jurisdiction, StringComparer.OrdinalIgnoreCase))
        {
            return false;
        }

        return (request.HomeJurisdictions ?? []).Any(home => _reciprocity.Find(home, rule.Jurisdiction, request.PayDate) is not null)
            && ElectionFor(rule.Jurisdiction, request)?.Value(IncomeTaxReciprocityOptions.CertificateFieldName) == "true";
    }

    private static IncomeTaxElection ElectionFor(string jurisdiction, IncomeTaxRequest request)
        => (request.Elections ?? []).FirstOrDefault(candidate => string.Equals(candidate?.Jurisdiction, jurisdiction, StringComparison.OrdinalIgnoreCase));

    // The places of the rules in the list, each after the rules whose taxes it reads; the list's own order otherwise. A
    // circle can't be saved; were there one, its rules keep the list's order.
    private List<int> InOrder(List<IncomeTaxRule> rules, IncomeTaxRequest request)
    {
        var usesOthers = rules.ConvertAll(rule => WithholdingMethod(rule)?.UsesOtherTaxes == true);
        var remaining = Enumerable.Range(0, rules.Count).ToList();
        var ordered = new List<int>(rules.Count);

        bool Reads(int reader, int read)
        {
            var rule = rules[reader];
            var other = rules[read];

            if (reader == read)
            {
                return false;
            }

            if (rule.ShareOfTaxCode is not null)
            {
                return other.ShareOfTaxCode is null || string.Equals(rule.ShareOfTaxCode, other.TaxCode, StringComparison.OrdinalIgnoreCase);
            }

            return other.ShareOfTaxCode is null
                && ((usesOthers[reader] && !usesOthers[read] && !IsCredited(other, rule, request))
                    || (rule.DeductedTaxCodes ?? []).Contains(other.TaxCode, StringComparer.OrdinalIgnoreCase)
                    || IsCredited(rule, other, request));
        }

        while (remaining.Count > 0)
        {
            var next = remaining.FindIndex(index => !remaining.Any(other => Reads(index, other)));
            var place = Math.Max(0, next);

            ordered.Add(remaining[place]);
            remaining.RemoveAt(place);
        }

        return ordered;
    }

    // Whether the tax of the state a person lives in is lowered by another state's tax on the same wages.
    private static bool IsCredited(IncomeTaxRule home, IncomeTaxLine work, IncomeTaxRequest request)
        => IsCredited(home, new IncomeTaxRule { Jurisdiction = work.Jurisdiction, Category = work.Category, Payer = work.Payer, Program = work.Program }, request);

    private static bool IsCredited(IncomeTaxRule home, IncomeTaxRule work, IncomeTaxRequest request)
        => home.ResidentCredit != IncomeTaxResidentCredit.None
            && work.Payer == IncomeTaxPayer.Employee
            && string.IsNullOrEmpty(work.Program)
            && string.Equals(work.Category, IncomeTaxCategories.IncomeTax, StringComparison.OrdinalIgnoreCase)
            && work.Jurisdiction.Split('-').Length == 2
            && !string.Equals(StateOf(home.Jurisdiction), StateOf(work.Jurisdiction), StringComparison.OrdinalIgnoreCase)
            && string.Equals(home.Jurisdiction.Split('-')[0], work.Jurisdiction.Split('-')[0], StringComparison.OrdinalIgnoreCase)
            && (request.HomeJurisdictions ?? []).Contains(home.Jurisdiction, StringComparer.OrdinalIgnoreCase)
            && !(request.HomeJurisdictions ?? []).Contains(work.Jurisdiction, StringComparer.OrdinalIgnoreCase);

    // The wages other states' unemployment insurance already took from the same payer this year: they use up this
    // state's wage base too. Several taxes of one state are on the same wages, so its largest counts.
    private static decimal OtherStatesWages(IncomeTaxRule rule, IReadOnlyList<IncomeTaxRule> all, IncomeTaxRequest request)
        => rule.WageBase is null || !string.Equals(rule.Category, IncomeTaxCategories.Unemployment, StringComparison.OrdinalIgnoreCase) || !GoesByUnemploymentState(rule, request)
            ? 0m
            : all.Where(other => string.Equals(other.Category, rule.Category, StringComparison.OrdinalIgnoreCase)
                    && other.Payer == rule.Payer
                    && other.WageBase is not null
                    && GoesByUnemploymentState(other, request)
                    && !string.Equals(StateOf(other.Jurisdiction), StateOf(rule.Jurisdiction), StringComparison.OrdinalIgnoreCase))
                .GroupBy(other => StateOf(other.Jurisdiction), StringComparer.OrdinalIgnoreCase)
                .Sum(state => state.Max(other => request.ToDate(other.TaxCode).YearTaxableIncome));

    // A claim to be exempt that lasts for a year: after its last day the person is withheld on as if the form had nothing
    // on it but its default status, and the pay says so.
    private IncomeTaxRequest EndExemptions(IncomeTaxRequest request, IncomeTaxResult result)
    {
        foreach (var election in (request.Elections ?? []).ToList())
        {
            if (election?.Value(ExemptFieldName) == "true"
                && election.EffectiveFrom is { } claimed
                && _elections.For(election.Jurisdiction)?.ExemptionEndsOn(claimed) is { } last
                && request.PayDate > last)
            {
                election.Values = new Dictionary<string, string>(StringComparer.Ordinal);
                result.Warnings.Add(S["The claim to be exempt from {0} income tax withholding ended on {1}: tax was withheld as for a single person with no adjustments. Ask for a new form.", election.Jurisdiction, last.ToString("d", CultureInfo.CurrentCulture)]);
            }
        }

        return request;
    }

    // The election a rule reads. A city or county tax that reads the state's certificate takes the certificate's own line
    // for it (Allowances:US-NY-NYC) in place of the state's, and never the state's extra withholding.
    private static IncomeTaxElection CertificateOf(IncomeTaxRule rule, IncomeTaxRequest request)
    {
        var election = ElectionFor(rule.ElectionsFrom ?? rule.Jurisdiction, request);

        if (election is null || rule.ElectionsFrom is null || string.Equals(rule.ElectionsFrom, rule.Jurisdiction, StringComparison.OrdinalIgnoreCase))
        {
            return election;
        }

        var suffix = ":" + rule.Jurisdiction;
        var values = new Dictionary<string, string>(election.Values ?? [], StringComparer.Ordinal);

        values.Remove(ExtraWithholdingFieldName);

        foreach (var (name, value) in election.Values ?? [])
        {
            if (name.EndsWith(suffix, StringComparison.OrdinalIgnoreCase))
            {
                values[name[..^suffix.Length]] = value;
            }
        }

        return new IncomeTaxElection { Jurisdiction = election.Jurisdiction, EffectiveFrom = election.EffectiveFrom, Values = values };
    }

    // The part of the period a rule taxes: all of it, but for a state or city that taxes only the work done in it.
    private static decimal ShareOfWork(IncomeTaxRule rule, IncomeTaxRequest request)
    {
        if (request.Places is not { Count: > 0 } places
            || !rule.Jurisdiction.Contains('-', StringComparison.Ordinal)
            || GoesByUnemploymentState(rule, request)
            || (!rule.ByPlaceOfWork && (request.HomeJurisdictions ?? []).Contains(PlaceOf(rule), StringComparer.OrdinalIgnoreCase)))
        {
            return 1m;
        }

        return Math.Clamp(places.Where(place => (place?.Jurisdictions ?? []).Contains(PlaceOf(rule), StringComparer.OrdinalIgnoreCase)).Sum(place => place.Share), 0m, 1m);
    }

    // The part of the pay a state leaves to the states that withheld from it, for a resident who works elsewhere.
    private static decimal ShareTaxedElsewhere(IncomeTaxRule rule, IncomeTaxRequest request, IReadOnlyList<IncomeTaxLine> others)
    {
        if (rule.ResidentCredit != IncomeTaxResidentCredit.NotWithheld)
        {
            return 0m;
        }

        var taxed = others.Where(line => IsCredited(rule, line, request)).Select(line => line.Jurisdiction).ToHashSet(StringComparer.OrdinalIgnoreCase);

        return taxed.Count == 0
            ? 0m
            : request.Places is not { Count: > 0 } places
                ? 1m
                : Math.Clamp(places.Where(place => (place?.Jurisdictions ?? []).Any(taxed.Contains)).Sum(place => place.Share), 0m, 1m);
    }

    // What is taxed of a category: the figure for the rule's place when some pay is taxed differently there
    // (IncomeTax@US-PA), else the category's.
    private static decimal IncomeOf(IDictionary<string, decimal> income, IncomeTaxRule rule)
        => income is null
            ? 0m
            : income.TryGetValue($"{rule.Category}@{rule.Jurisdiction}", out var amount)
                || income.TryGetValue($"{rule.Category}@{StateOf(rule.Jurisdiction)}", out amount)
                || income.TryGetValue(rule.Category, out amount) ? amount : 0m;

    private static bool WorksOnlyElsewhere(IncomeTaxRequest request, string jurisdiction)
    {
        var country = jurisdiction.Split('-')[0];
        var work = (request.WorkJurisdictions ?? []).Where(candidate => !string.IsNullOrEmpty(candidate)).ToList();

        return work.Count > 0 && work.All(candidate => !string.Equals(candidate.Split('-')[0], country, StringComparison.OrdinalIgnoreCase));
    }

    // The state or province of a jurisdiction: US-MI for US-MI-DETROIT.
    private static string StateOf(string jurisdiction)
    {
        var parts = jurisdiction.Split('-');

        return parts.Length < 2 ? jurisdiction : parts[0] + "-" + parts[1];
    }

    // A tax whose latest rule ended before the pay date may still be owed: a version that starts later, or none at all,
    // doesn't make up for the missing one. A tax that only starts after the pay date is information.
    private void AddEnded(List<IncomeTaxRule> candidates, IReadOnlyList<IncomeTaxRule> all, IncomeTaxRequest request, IncomeTaxResult result)
    {
        foreach (var versions in candidates
            .GroupBy(rule => rule.TaxCode ?? string.Empty, StringComparer.OrdinalIgnoreCase)
            .OrderBy(group => group.Key, StringComparer.Ordinal))
        {
            // A version in effect that isn't for this person means the tax isn't either.
            if (all.Any(rule => string.Equals(rule.TaxCode ?? string.Empty, versions.Key, StringComparison.OrdinalIgnoreCase) && rule.AppliesOn(request.PayDate)))
            {
                continue;
            }

            var ended = versions.Where(rule => rule.EffectiveTo < request.PayDate).OrderByDescending(rule => rule.EffectiveTo).FirstOrDefault();

            if (ended is null)
            {
                var first = versions.OrderBy(rule => rule.EffectiveFrom).First();

                result.Warnings.Add(S["{0} ({1}) starts on {2}, after the pay date: it was not calculated.", first.Name, first.TaxCode, first.EffectiveFrom.ToString("d", CultureInfo.CurrentCulture)]);
            }
            else if (!ended.EndsForGood)
            {
                result.Problems.Add(new IncomeTaxProblem(IncomeTaxProblemCodes.RuleEnded, ended.TaxCode, ended.Jurisdiction, S["{0} ({1}) was not calculated: its last rule ended on {2}. Run the recipe with the new year's rules, or add a version from the next day. If the tax was repealed or replaced, mark the rule as ended for good.", ended.Name, ended.TaxCode, ended.EffectiveTo.Value.ToString("d", CultureInfo.CurrentCulture)]));
            }
        }
    }

    // A tax a country pack ships rules for, with no rule here at all; and a registration nothing is known about.
    private void AddMissing(IReadOnlyList<IncomeTaxRule> all, IncomeTaxRequest request, HashSet<string> registered, SortedSet<string> unplaced, IncomeTaxResult result)
    {
        var codes = all.Select(rule => rule.TaxCode).Where(code => !string.IsNullOrEmpty(code)).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var warned = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var known = _coverage.Taxes.Select(tax => tax.TaxCode).ToHashSet(StringComparer.OrdinalIgnoreCase);

        foreach (var tax in _coverage.Taxes.OrderBy(tax => tax.TaxCode, StringComparer.Ordinal))
        {
            var rule = tax.ToRule();

            if (codes.Contains(tax.TaxCode) || !IsFor(rule, request, registered, unplaced))
            {
                continue;
            }

            // Someone may have entered the tax under a code of their own, or the payer may be registered in the state for
            // another tax only: say it, and stop nothing.
            var ownRule = rule.Jurisdiction.Contains('-', StringComparison.Ordinal)
                && all.Any(other => other.AppliesOn(request.PayDate)
                    && !known.Contains(other.TaxCode)
                    && string.Equals(other.Jurisdiction, rule.Jurisdiction, StringComparison.OrdinalIgnoreCase)
                    && string.Equals(other.Category, rule.Category, StringComparison.OrdinalIgnoreCase));

            if (tax.Optional || ownRule || !RegistersFor(rule, request))
            {
                if (warned.Add(rule.Jurisdiction + "|" + rule.Category))
                {
                    result.Warnings.Add(S["{0} has no income tax rule for {1}, so it was not calculated. Add it if the employer owes it.", rule.TaxCode, rule.Jurisdiction]);
                }

                continue;
            }

            result.Problems.Add(new IncomeTaxProblem(IncomeTaxProblemCodes.NoRuleForJurisdiction, rule.TaxCode, rule.Jurisdiction, S["{0} was not calculated: this site has no rule for it. Run the recipe with the rules of {1}, or record on the employer that the tax is calculated elsewhere.", rule.TaxCode, rule.Jurisdiction]));
        }

        var personal = (request.HomeJurisdictions ?? []).Concat(WorkedIn(request)).ToHashSet(StringComparer.OrdinalIgnoreCase);

        foreach (var jurisdiction in registered.Order(StringComparer.Ordinal))
        {
            if (_coverage.Covers(jurisdiction)
                || (jurisdiction.Contains('-', StringComparison.Ordinal) && !personal.Contains(jurisdiction))
                || all.Any(rule => string.Equals(rule.CollectedBy ?? rule.Jurisdiction, jurisdiction, StringComparison.OrdinalIgnoreCase)))
            {
                continue;
            }

            result.Warnings.Add(S["The employer is registered in {0}, but there is no income tax rule for it: no tax of {0} was calculated.", jurisdiction]);
        }

        // A city or district of a state where most places tax pay, that nobody entered a rule for.
        foreach (var place in personal
            .Where(jurisdiction => jurisdiction.Split('-').Length > 2 && _coverage.StatesWithUnlistedPlaces.Contains(StateOf(jurisdiction)) && registered.Contains(StateOf(jurisdiction)))
            .Where(jurisdiction => !_coverage.Covers(jurisdiction) && !all.Any(rule => string.Equals(rule.Jurisdiction, jurisdiction, StringComparison.OrdinalIgnoreCase)))
            .Order(StringComparer.Ordinal))
        {
            result.Warnings.Add(S["This site has no rule for a local income tax of {0}, so none was calculated. If the place has one, add its rule.", place]);
        }

        // A state with an income tax the person lives or works in, where the payer isn't registered: it may have to be.
        if (request.IncomeKind == IncomeKind.Contractor || registered.Count == 0)
        {
            return;
        }

        foreach (var state in personal
            .Where(jurisdiction => jurisdiction.Split('-').Length == 2 && !registered.Contains(jurisdiction))
            .Where(jurisdiction => _coverage.Taxes.Any(tax => string.Equals(tax.Jurisdiction, jurisdiction, StringComparison.OrdinalIgnoreCase)
                && string.Equals(tax.ToRule().Category, IncomeTaxCategories.IncomeTax, StringComparison.OrdinalIgnoreCase)
                && !registered.Contains(tax.CollectedBy ?? tax.Jurisdiction)))
            .Order(StringComparer.Ordinal))
        {
            result.Warnings.Add(S["The person lives or works in {0}, where the employer isn't registered: no tax of {0} was calculated. Add the registration if the employer has to withhold there.", state]);
        }
    }

    // Whether the payer's registration covers the rule's tax category: one with no category covers every tax.
    private static bool RegistersFor(IncomeTaxRule rule, IncomeTaxRequest request)
    {
        var collector = rule.CollectedBy ?? rule.Jurisdiction;
        var registrations = (request.Registrations ?? []).Where(registration => string.Equals(registration?.Jurisdiction, collector, StringComparison.OrdinalIgnoreCase)).ToList();

        return registrations.Count == 0
            || registrations.Any(registration => registration.Categories is not { Count: > 0 } || registration.Categories.Contains(rule.Category, StringComparer.OrdinalIgnoreCase));
    }

    // What keeps a rule in effect from being worked out: its table, or the payer's own rate.
    private async Task<IncomeTaxProblem> UnableAsync(IncomeTaxRule rule, IncomeTaxRequest request, CancellationToken cancellationToken)
    {
        if (rule.ShareOfTaxCode is not null)
        {
            return null;
        }

        var withholding = WithholdingMethod(rule);
        List<string> tableIds = withholding is not null
            ? [.. withholding.Tables.Where(table => table.Required).Select(table => rule.Tables?.GetValueOrDefault(table.Key)), .. (rule.Tables?.Values ?? Enumerable.Empty<string>()).Where(id => !string.IsNullOrEmpty(id)).Distinct(StringComparer.OrdinalIgnoreCase)]
            : _methods.GetMethod(rule.Method) is { } method && method.Inputs.HasFlag(TaxCalculationMethodInputs.TaxTable) ? [rule.TaxTableId] : [];
        var day = request.PayDate.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);

        foreach (var tableId in tableIds)
        {
            var table = string.IsNullOrEmpty(tableId) ? null : await _tables.FindByIdAsync(tableId, cancellationToken);

            if (table is null || (table.EffectiveFromUtc is { } from && from.Date > day) || (table.EffectiveToUtc is { } to && to.Date < day))
            {
                return new IncomeTaxProblem(IncomeTaxProblemCodes.TableNotInEffect, rule.TaxCode, rule.Jurisdiction, S["{0} ({1}) was not calculated: its tax table is missing or not in effect on the pay date.", rule.Name, rule.TaxCode]);
            }
        }

        if (IncomeTaxLocalCodes.IsRequired(rule) && CertificateOf(rule, request)?.Value(ExemptFieldName) != "true" && IncomeTaxLocalCodes.Missing(rule, CertificateOf(rule, request)) is { } missing)
        {
            return new IncomeTaxProblem(IncomeTaxProblemCodes.NoLocalCode, rule.TaxCode, rule.Jurisdiction, missing.Length == 0
                ? S["{0} ({1}) was not calculated: the person's certificate has no local code. Enter it on the pay profile.", rule.Name, rule.TaxCode]
                : S["{0} ({1}) was not calculated: the local code {2} on the person's certificate isn't one it has a rate for. Check it on the pay profile.", rule.Name, rule.TaxCode, missing]);
        }

        if ((rule.MinimumEmployees is not null || rule.MaximumEmployees is not null) && request.PayerFacts?.EmployeesIn(rule.Jurisdiction) is null)
        {
            return new IncomeTaxProblem(IncomeTaxProblemCodes.NoPayerValue, rule.TaxCode, rule.Jurisdiction, S["{0} ({1}) was not calculated: it goes by how many people the employer has in {2}, which isn't known. Enter the number on the employer's page.", rule.Name, rule.TaxCode, rule.Jurisdiction]);
        }

        if ((rule.HourlyAmount is not null || rule.PayerValue == IncomeTaxPayerValueKinds.HourlyAmount) && request.Hours is null && !(request.Places ?? []).Any(place => place?.Hours is not null))
        {
            return new IncomeTaxProblem(IncomeTaxProblemCodes.NoHours, rule.TaxCode, rule.Jurisdiction, S["{0} ({1}) was not calculated: it goes by the hours worked, and this pay has none. Enter the hours of the period.", rule.Name, rule.TaxCode]);
        }

        if (rule.PayerValue == IncomeTaxPayerValueKinds.HourlyAmount && rule.HourlyAmount is null && PayerValueFor(rule, request) is null)
        {
            return new IncomeTaxProblem(IncomeTaxProblemCodes.NoPayerValue, rule.TaxCode, rule.Jurisdiction, S["{0} ({1}) was not calculated: the employer has no amount for each hour on the pay date. Enter the amount from the agency's notice on the employer's page.", rule.Name, rule.TaxCode]);
        }

        return rule.PayerValue == IncomeTaxPayerValueKinds.Rate && rule.Rate is null && PayerValueFor(rule, request) is null
            ? new IncomeTaxProblem(IncomeTaxProblemCodes.NoPayerValue, rule.TaxCode, rule.Jurisdiction, S["{0} ({1}) was not calculated: the employer has no rate for it on the pay date. Enter the rate the agency assigned on the employer's page.", rule.Name, rule.TaxCode])
            : null;
    }

    /// <summary>
    /// Gets where a person works within a jurisdiction's country, when it is known: the work jurisdictions of that
    /// country, with the country itself.
    /// </summary>
    /// <param name="request">The request.</param>
    /// <param name="jurisdiction">A jurisdiction of the country, such as CA-ON.</param>
    /// <returns>The place of work, or <see langword="null"/> when no work jurisdiction of the country is known.</returns>
    public static HashSet<string> PlaceOfWork(IncomeTaxRequest request, string jurisdiction)
    {
        ArgumentNullException.ThrowIfNull(request);

        var country = jurisdiction?.Split('-')[0];
        var work = (request.WorkJurisdictions ?? [])
            .Where(candidate => candidate.StartsWith(country + "-", StringComparison.OrdinalIgnoreCase))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        if (work.Count == 0)
        {
            return null;
        }

        work.Add(country);

        return work;
    }

    /// <summary>
    /// Gets whether a rule applies to a person by where they live and work: any rule of <see cref="IncomeTaxResidency.Any"/>;
    /// a resident's rule only when its jurisdiction is among the person's home jurisdictions; a nonresident's rule only
    /// when it is among their work jurisdictions and not among their home ones.
    /// </summary>
    /// <param name="rule">The rule.</param>
    /// <param name="request">The request.</param>
    /// <returns>Whether it applies.</returns>
    public static bool AppliesToResidency(IncomeTaxRule rule, IncomeTaxRequest request)
    {
        ArgumentNullException.ThrowIfNull(rule);
        ArgumentNullException.ThrowIfNull(request);

        var home = (request.HomeJurisdictions ?? []).Contains(PlaceOf(rule), StringComparer.OrdinalIgnoreCase);

        return rule.Residency switch
        {
            IncomeTaxResidency.Resident => home,
            IncomeTaxResidency.Nonresident => !home && WorkedIn(request).Contains(PlaceOf(rule), StringComparer.OrdinalIgnoreCase),
            _ => true,
        };
    }

    /// <summary>
    /// Keeps, of the rules that share an exclusive group, only the one with the lowest group priority (then the lowest
    /// jurisdiction and tax code); a rule of no group is always kept.
    /// </summary>
    /// <param name="rules">The rules that apply.</param>
    /// <returns>The rules worked out.</returns>
    public static IEnumerable<IncomeTaxRule> Exclusive(IEnumerable<IncomeTaxRule> rules)
    {
        ArgumentNullException.ThrowIfNull(rules);

        var list = rules.ToList();
        var winners = list
            .Where(rule => !string.IsNullOrWhiteSpace(rule.ExclusiveGroup))
            .GroupBy(rule => rule.ExclusiveGroup.Trim(), StringComparer.OrdinalIgnoreCase)
            .Select(group => group
                .OrderBy(rule => rule.GroupPriority)
                .ThenBy(rule => rule.Jurisdiction, StringComparer.Ordinal)
                .ThenBy(rule => rule.TaxCode, StringComparer.Ordinal)
                .First())
            .ToHashSet();

        return list.Where(rule => string.IsNullOrWhiteSpace(rule.ExclusiveGroup) || winners.Contains(rule));
    }

    /// <summary>
    /// Gets the payer's registration that covers a rule's tax: of the registrations with the jurisdiction that collects
    /// the tax, the one that covers the rule's tax category, else one that names no category, else the first.
    /// </summary>
    /// <param name="rule">The rule.</param>
    /// <param name="registrations">The payer's registrations.</param>
    /// <returns>The registration, or <see langword="null"/>.</returns>
    public static IncomeTaxRegistration RegistrationFor(IncomeTaxRule rule, IEnumerable<IncomeTaxRegistration> registrations)
    {
        ArgumentNullException.ThrowIfNull(rule);

        var collector = rule.CollectedBy ?? rule.Jurisdiction;
        var candidates = (registrations ?? [])
            .Where(registration => string.Equals(registration?.Jurisdiction, collector, StringComparison.OrdinalIgnoreCase))
            .ToList();

        return candidates.FirstOrDefault(registration => (registration.Categories ?? []).Contains(rule.Category, StringComparer.OrdinalIgnoreCase))
            ?? candidates.FirstOrDefault(registration => registration.Categories is not { Count: > 0 })
            ?? candidates.FirstOrDefault();
    }

    /// <summary>
    /// Gets the value the payer has for a rule's tax on the pay date, by the rule's tax code, or <see langword="null"/>.
    /// </summary>
    /// <param name="rule">The rule.</param>
    /// <param name="request">The request, with the payer's values.</param>
    /// <returns>The value, or <see langword="null"/>.</returns>
    public static decimal? PayerValueFor(IncomeTaxRule rule, IncomeTaxRequest request)
    {
        ArgumentNullException.ThrowIfNull(rule);
        ArgumentNullException.ThrowIfNull(request);

        return string.IsNullOrEmpty(rule.TaxCode)
            ? null
            : (request.PayerValues ?? []).FirstOrDefault(value => string.Equals(value?.TaxCode, rule.TaxCode, StringComparison.OrdinalIgnoreCase))?.Value;
    }

    // The limits of a year that depend on more than the rule: the wages other states' unemployment insurance took, and the
    // most the tax comes to for this person.
    private readonly record struct YearLimits(decimal OtherStatesWages, decimal? Maximum);

    // The months of the pay date's year a person owes a tax for: all of them, but for a tax prorated by months.
    private static ContributionMonths MonthsOwed(IncomeTaxRule rule, IncomeTaxRequest request)
        => rule.ProratedByMonths ? ContributionMonths.Of(CertificateOf(rule, request), request.PayDate.Year) : ContributionMonths.AllYear;

    // The most a tax comes to in a year for this person, before what was taken of it: the rule's maximum for the months it is
    // owed, less what taxes that share it took, each turned into this rule's rate.
    private static decimal? YearlyMaximum(IncomeTaxRule rule, IReadOnlyList<IncomeTaxRule> all, IncomeTaxRequest request)
    {
        if (rule.YearlyMaximum is not { } maximum)
        {
            return null;
        }

        maximum *= MonthsOwed(rule, request).Share;

        foreach (var code in rule.MaximumSharedWith ?? [])
        {
            var taken = request.ToDate(code).YearTax;
            var rate = RateOf(code);

            if (taken != 0 && rate > 0)
            {
                maximum -= taken * RateOf(rule.TaxCode) / rate;
            }
        }

        return Math.Round(Math.Max(0, maximum), 2, MidpointRounding.AwayFromZero);

        // The rate of a tax on the pay date; a share's is its part of the tax it is a share of.
        decimal RateOf(string code)
        {
            var found = all.FirstOrDefault(other => other.Enabled && other.AppliesOn(request.PayDate) && string.Equals(other.TaxCode, code, StringComparison.OrdinalIgnoreCase));

            return found?.ShareOfTaxCode is { } of && !string.Equals(of, code, StringComparison.OrdinalIgnoreCase)
                ? RateOf(of) * (found.ShareMultiplier ?? 1m)
                : found?.Rate ?? 0m;
        }
    }

    // What was taken of a tax earlier: from the person, and by the payer in their place, which counts toward its limits too.
    private static IncomeTaxToDate ToDate(IncomeTaxRule rule, IncomeTaxRequest request)
    {
        var toDate = request.ToDate(rule.TaxCode);

        if (rule.PayerValue != IncomeTaxPayerValueKinds.PaidShare)
        {
            return toDate;
        }

        var paid = request.ToDate(IncomeTaxPayerValueKinds.PaidCode(rule.TaxCode));

        return new IncomeTaxToDate
        {
            YearTaxableIncome = toDate.YearTaxableIncome,
            YearTax = toDate.YearTax + paid.YearTax,
            QuarterTax = toDate.QuarterTax + paid.QuarterTax,
            PeriodTaxableIncome = toDate.PeriodTaxableIncome,
            PeriodTax = toDate.PeriodTax + paid.PeriodTax,
            PeriodFlatIncome = toDate.PeriodFlatIncome,
        };
    }

    // The part of an employee's tax the payer pays itself: it leaves the employee's line for one the employer pays.
    private static IncomeTaxLine PaidByPayer(IncomeTaxRule rule, IncomeTaxRequest request, IncomeTaxLine line)
    {
        if (rule.PayerValue != IncomeTaxPayerValueKinds.PaidShare || PayerValueFor(rule, request) is not { } percent || percent <= 0)
        {
            return null;
        }

        var tax = Math.Round(line.Amount, 2, MidpointRounding.AwayFromZero);
        var amount = Math.Round(tax * Math.Min(percent, 100m) / 100m, 2, MidpointRounding.AwayFromZero);

        line.Amount = tax - amount;

        return new IncomeTaxLine
        {
            TaxCode = IncomeTaxPayerValueKinds.PaidCode(line.TaxCode),
            Name = line.Name,
            Jurisdiction = line.Jurisdiction,
            CollectedBy = line.CollectedBy,
            Category = line.Category,
            Program = line.Program,
            Payer = IncomeTaxPayer.Employer,
            SubjectIncome = line.SubjectIncome,
            TaxableIncome = line.TaxableIncome,
            FlatIncome = line.FlatIncome,
            Amount = amount,
        };
    }

    // Whether no other pay of the quarter is expected: the next pay date of the frequency is in another quarter.
    private static bool IsLastOfQuarter(IncomeTaxRequest request)
    {
        var periods = Math.Max(1, request.PeriodsPerYear);
        var next = periods >= 26 ? request.PayDate.AddDays(364 / periods) : periods >= 13 ? request.PayDate.AddDays(15) : request.PayDate.AddMonths(Math.Max(1, 12 / periods));

        return next.Year != request.PayDate.Year || (next.Month - 1) / 3 != (request.PayDate.Month - 1) / 3;
    }

    private IIncomeTaxWithholdingMethod WithholdingMethod(IncomeTaxRule rule)
        => _withholdingMethods.FirstOrDefault(method => string.Equals(method.Name, rule.Method, StringComparison.OrdinalIgnoreCase));

    // A share of another tax of the same payment, such as an employer's share of a contribution, within its maximum.
    private static IncomeTaxLine Share(IncomeTaxRule rule, IncomeTaxRequest request, IEnumerable<IncomeTaxLine> lines, decimal? yearlyMaximum)
    {
        var of = lines.Where(line => string.Equals(line.TaxCode, rule.ShareOfTaxCode, StringComparison.OrdinalIgnoreCase)).ToList();

        if (of.Count == 0)
        {
            return null;
        }

        // The payer's own multiplier, such as a reduced Employment Insurance employer rate, replaces the rule's.
        var multiplier = rule.PayerValue == IncomeTaxPayerValueKinds.Multiplier && PayerValueFor(rule, request) is { } payerMultiplier
            ? payerMultiplier
            : rule.ShareMultiplier ?? 1m;
        var tax = Math.Round(of.Sum(line => line.Amount), 2, MidpointRounding.AwayFromZero) * multiplier;

        if (yearlyMaximum is { } maximum)
        {
            tax = Math.Min(tax, Math.Max(0, maximum - request.ToDate(rule.TaxCode).YearTax));
        }

        return Line(rule, of.Sum(line => line.TaxableIncome), tax, of.Sum(line => line.FlatIncome), of.Sum(line => line.SubjectIncome));
    }

    private async Task<IncomeTaxLine> CalculateRuleAsync(IncomeTaxRule rule, IIncomeTaxWithholdingMethod withholding, IncomeTaxRequest request, IReadOnlyList<IncomeTaxLine> others, YearLimits limits, CancellationToken cancellationToken)
    {
        // The payer's own rate or amount, the value it has for the tax's code on the pay date.
        if (rule.PayerValue is IncomeTaxPayerValueKinds.Rate or IncomeTaxPayerValueKinds.HourlyAmount && PayerValueFor(rule, request) is { } value)
        {
            rule = rule.WithPayerValue(value);
        }

        return await CalculateAsync(rule, withholding, request, others, limits, cancellationToken);
    }

    private async Task<IncomeTaxLine> CalculateAsync(IncomeTaxRule rule, IIncomeTaxWithholdingMethod withholding, IncomeTaxRequest request, IReadOnlyList<IncomeTaxLine> others, YearLimits limits, CancellationToken cancellationToken)
    {
        // The election of the rule's jurisdiction, or of the one it reads its election from (a city's tax that takes the
        // state certificate's exemptions).
        var certificate = CertificateOf(rule, request);
        var election = rule.UsesElections ? certificate : null;
        var exemptions = rule.ExemptionAllowance is { } exemptionAllowance && certificate?.Value(ExemptFieldName) != "true"
            && int.TryParse(certificate?.Value(ExemptionsFieldName), NumberStyles.Integer, CultureInfo.InvariantCulture, out var exemptionCount)
            ? Math.Max(0, exemptionCount) * exemptionAllowance
            : 0m;
        var share = ShareOfWork(rule, request) * (1m - ShareTaxedElsewhere(rule, request, others));
        var regular = Math.Round(IncomeOf(request.Income, rule) * share, 2, MidpointRounding.AwayFromZero);
        var supplemental = Math.Round(IncomeOf(request.SupplementalIncome, rule) * share, 2, MidpointRounding.AwayFromZero);
        var subject = regular + supplemental;

        // Outside the months the person owes it, there is no tax and nothing to report.
        if (!MonthsOwed(rule, request).Includes(request.PayDate.Month))
        {
            return null;
        }

        // Once a quarter, for someone still paid at its end.
        if (rule.QuarterlyAmount is { } quarterly)
        {
            return subject <= 0 || !IsLastOfQuarter(request) || ToDate(rule, request).QuarterTax > 0 ? null : Line(rule, subject, quarterly, 0, subject);
        }

        // Once a month, on the pay that brings the month's to the amount from which it is owed. Until then the pay is kept
        // on the line, for the next one of the month to add to.
        if (rule.MonthlyAmount is { } monthly)
        {
            var month = ToDate(rule, request);
            var owed = month.MonthTax <= 0 && month.MonthTaxableIncome + subject >= (rule.MonthlyThreshold ?? 0m);

            return subject <= 0 ? null : Line(rule, subject, owed ? monthly : 0m, 0, subject);
        }

        // An amount a year by the place of work, such as Pennsylvania's local services tax: a small one at once, a larger
        // one in equal parts of the year's pays, never more than the year's in all.
        if (IncomeTaxLocalCodes.YearlyAmount(rule, certificate) is { } localAmount)
        {
            var part = localAmount <= IncomeTaxLocalCodes.AtOnce(rule) ? localAmount : Math.Truncate(localAmount / Math.Max(1, request.PeriodsPerYear) * 100m) / 100m;
            var left = Math.Max(0m, localAmount - ToDate(rule, request).YearTax);

            return subject <= 0 || certificate?.Value(ExemptFieldName) == "true" ? null : Line(rule, subject, Math.Min(part, left), 0, subject);
        }

        // A tax on hours, whatever the wages.
        if (rule.HourlyAmount is { } hourly)
        {
            var hours = HoursFor(rule, request);
            var hourTax = hourly * hours;

            return hours <= 0 ? null : Line(rule, subject, rule.YearlyMaximum is { } hourMaximum ? Math.Min(hourTax, Math.Max(0, hourMaximum - ToDate(rule, request).YearTax)) : hourTax, 0, subject);
        }

        // Nothing is taken from small yearly totals; the payment that reaches the amount is taxed in full.
        if (rule.PaymentThreshold is { } paymentThreshold && !request.PaymentThresholdReached
            && IncomeOf(request.YearIncome, rule) + subject < paymentThreshold)
        {
            return null;
        }

        var periods = Math.Max(1, request.PeriodsPerYear);
        var toDate = ToDate(rule, request);

        // The part of the year's supplemental income above a threshold is withheld at its own rate, whatever the
        // method and the election (such as a mandatory rate on supplemental wages over a million).
        var excess = 0m;

        if (rule.SupplementalExcessRate is not null && rule.SupplementalExcessThreshold is { } excessThreshold && supplemental > 0)
        {
            var before = IncomeOf(request.YearSupplementalIncome, rule);

            excess = Math.Min(supplemental, Math.Max(0, before + supplemental - excessThreshold) - Math.Max(0, before - excessThreshold));
            supplemental -= excess;
        }

        var excessTax = excess * (rule.SupplementalExcessRate ?? 0) / 100m;

        if (election?.Value("Exempt") == "true")
        {
            // Opted out of a local tax's formula, with an amount of their own for it on the state's certificate.
            var named = rule.ElectionsFrom is not null && toDate.PeriodTax == 0 && decimal.TryParse(election.Value(ExtraWithholdingFieldName), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var amount) ? amount : 0m;

            return subject > 0 ? Line(rule, subject, excessTax + named, excess, subject) : null;
        }

        var ownSupplemental = withholding?.HandlesSupplementalIncome == true;
        var flat = !ownSupplemental && request.SupplementalMethod == SupplementalWithholdingMethod.Flat && rule.SupplementalRate is not null;

        // Supplemental income paid alone and aggregated is withheld on with the regular pay of a period (the latest one,
        // when no earlier payment of this period had any), as an income tax table expects a whole period.
        var aloneWith = !flat && !ownSupplemental && regular <= 0 && supplemental > 0 && request.RegularIncomePerPeriod is not null
            ? Math.Max(0, IncomeOf(request.RegularIncomePerPeriod, rule) * share)
            : 0m;

        // Paid apart, for a state that doesn't withhold on it with the pay of a period.
        var apart = !flat && !ownSupplemental && withholding is not null && regular <= 0 && supplemental > 0 ? rule.SupplementalBasis : IncomeTaxSupplementalBasis.Period;

        if (!flat && !ownSupplemental)
        {
            regular += supplemental;
            supplemental = 0;
        }

        // What is reported as worked out on: the income before a basic exemption.
        var reported = regular + supplemental;

        // A threshold taxes only the part of the year's income over it.
        if (rule.WageThreshold is { } threshold)
        {
            // Owed for some months only: the threshold is their part of the year's, on the income of those months.
            var months = MonthsOwed(rule, request);
            var before = months.Count < 12 && rule.ThresholdIncomeOf is { Count: > 0 } codes
                ? codes.Sum(code => request.ToDate(code).YearTaxableIncome)
                : IncomeOf(request.YearIncome, rule);
            var total = regular + supplemental;

            threshold *= months.Share;
            regular = Math.Max(0, before + total - threshold) - Math.Max(0, before - threshold);
            supplemental = 0;
            reported = regular;
        }

        // A wage base taxes only the income left under it this year: regular income first, then supplemental.
        if (rule.WageBase is { } wageBase)
        {
            var room = Math.Max(0, wageBase - toDate.YearTaxableIncome - limits.OtherStatesWages);

            regular = Math.Min(regular, room);
            supplemental = Math.Min(supplemental, room - regular);
            reported = regular + supplemental;
        }

        // A yearly exemption is taken off each pay in proportion to the periods of a year (regular income first), cut to
        // cents as the CRA and Revenu Québec do (3,500 ÷ 26 = 134.61).
        if (rule.YearlyExemption is { } exemption && exemption > 0)
        {
            // An earlier pay of the same period already used its part.
            var exempt = Math.Max(0, (Math.Truncate(exemption / periods * 100m) / 100m) - toDate.PeriodTaxableIncome);
            var fromRegular = Math.Min(regular, exempt);

            regular -= fromRegular;

            if (!ownSupplemental)
            {
                supplemental = Math.Max(0, supplemental - (exempt - fromRegular));
            }
        }

        // A second payment in a period (a bonus paid on its own, a correction) is withheld on the period's total less
        // what the earlier payments of the period were withheld on, as an income tax table expects a whole period.
        // Income an earlier payment withheld on at the flat supplemental rate is not part of that total.
        var prior = (rule.Annualize || withholding is not null) && !ownSupplemental
            ? Math.Max(0, toDate.PeriodTaxableIncome - toDate.PeriodFlatIncome)
            : 0;

        if (prior == 0 && (rule.Annualize || withholding is not null))
        {
            prior = aloneWith;
        }
        var tax = 0m;

        if (ownSupplemental)
        {
            if (regular > 0 || supplemental > 0)
            {
                tax = await WithholdAsync(rule, withholding, request, election, regular, supplemental, others, cancellationToken);
            }
        }
        else if (apart == IncomeTaxSupplementalBasis.Year)
        {
            var year = prior * periods;

            tax = Math.Max(0, await WithholdAsync(rule, withholding, request, election, year + regular, 0, others, cancellationToken, periods: 1) - await WithholdAsync(rule, withholding, request, election, year, 0, others, cancellationToken, periods: 1));
        }
        else if (apart == IncomeTaxSupplementalBasis.Alone)
        {
            tax = await WithholdAsync(rule, withholding, request, WithoutAllowances(election), regular, 0, others, cancellationToken);
        }
        else
        {
            if (regular > 0)
            {
                tax = prior > 0
                    ? Math.Max(0, await RegularAsync(rule, withholding, request, election, exemptions, prior + regular, WithPeriodTaxes(rule, request, others, withThisPay: true), cancellationToken) - await RegularAsync(rule, withholding, request, election, exemptions, prior, WithPeriodTaxes(rule, request, others, withThisPay: false), cancellationToken))
                    : await RegularAsync(rule, withholding, request, election, exemptions, regular, others, cancellationToken);
            }

            if (supplemental > 0)
            {
                tax += FlatSupplemental(rule, request, supplemental, share);
            }
        }

        // Extra withholding is once a period, with the income the tables withhold on: never on supplemental income
        // withheld on at the flat rate.
        if (election is not null && prior == 0 && decimal.TryParse(election.Value("ExtraWithholding"), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var extra) && regular > 0)
        {
            tax += extra;
        }

        tax += excessTax;

        // The state a person lives in takes what is left after the state they worked in, on the same wages.
        if (rule.ResidentCredit == IncomeTaxResidentCredit.Difference)
        {
            tax -= Math.Min(Math.Max(0, tax), others.Where(line => IsCredited(rule, line, request)).Sum(line => line.Amount));
        }

        if (rule.WeeklyMaximum is { } weeklyMaximum)
        {
            tax = Math.Min(tax, Math.Max(0, (weeklyMaximum * 52m / periods) - toDate.PeriodTax));
        }

        if (limits.Maximum is { } maximum)
        {
            tax = Math.Min(tax, Math.Max(0, maximum - toDate.YearTax));
        }

        var taxable = reported + excess;

        // A tax that applied and came to nothing keeps its wages: a return and a year-end form report them.
        if ((tax <= 0 && taxable <= 0 && subject <= 0) || (rule.WageThreshold is not null && tax <= 0))
        {
            return null;
        }

        var line = Line(rule, taxable, tax, flat ? supplemental + excess : excess, subject);

        line.LocalCode = IncomeTaxLocalCodes.Used(rule, election);

        return line;
    }

    // Supplemental income at the flat rate of its kind, or the rule's when its kind has none.
    private static decimal FlatSupplemental(IncomeTaxRule rule, IncomeTaxRequest request, decimal supplemental, decimal share)
    {
        var tax = 0m;
        var left = supplemental;

        foreach (var (kind, rate) in rule.SupplementalRates ?? [])
        {
            if (request.SupplementalIncomeByKind?.TryGetValue(kind, out var income) == true)
            {
                var amount = Math.Min(left, Math.Round(IncomeOf(income, rule) * share, 2, MidpointRounding.AwayFromZero));

                tax += amount * rate / 100m;
                left -= amount;
            }
        }

        return tax + (left * rule.SupplementalRate.Value / 100m);
    }

    // The hours a rule taxes: those worked in its place, or all of the period's.
    private static decimal HoursFor(IncomeTaxRule rule, IncomeTaxRequest request)
        => rule.Jurisdiction.Contains('-', StringComparison.Ordinal) && (request.Places ?? []).Any(place => place?.Hours is not null)
            ? request.Places.Where(place => (place?.Jurisdictions ?? []).Contains(rule.Jurisdiction, StringComparer.OrdinalIgnoreCase)).Sum(place => place.Hours ?? 0m)
            : request.Hours ?? 0m;

    // A later pay of a period is worked out on the period's total: the taxes it deducts are the period's too.
    private static IReadOnlyList<IncomeTaxLine> WithPeriodTaxes(IncomeTaxRule rule, IncomeTaxRequest request, IReadOnlyList<IncomeTaxLine> others, bool withThisPay)
    {
        var earlier = (rule.DeductedTaxCodes ?? [])
            .Select(code => new IncomeTaxLine { TaxCode = code, Amount = request.ToDate(code).PeriodTax })
            .Where(line => line.Amount != 0)
            .ToList();

        return earlier.Count == 0 ? others : withThisPay ? [.. others, .. earlier] : earlier;
    }

    private static IncomeTaxLine Line(IncomeTaxRule rule, decimal taxableIncome, decimal tax, decimal flatIncome, decimal subjectIncome)
        => new()
        {
            SubjectIncome = subjectIncome,
            FlatIncome = flatIncome,
            TaxCode = rule.TaxCode,
            Name = rule.Name,
            Jurisdiction = rule.Jurisdiction,
            CollectedBy = rule.CollectedBy ?? rule.Jurisdiction,
            Category = rule.Category,
            Program = rule.Program,
            Payer = rule.Payer,
            TaxableIncome = taxableIncome,
            Amount = Math.Max(0, tax),
        };

    // The tax of a period's regular income: by the withholding method, or by Taxation's method (annualized, less
    // allowances and the yearly amount of the exemptions claimed).
    private async Task<decimal> RegularAsync(IncomeTaxRule rule, IIncomeTaxWithholdingMethod withholding, IncomeTaxRequest request, IncomeTaxElection election, decimal exemptions, decimal regular, IReadOnlyList<IncomeTaxLine> others, CancellationToken cancellationToken)
    {
        if (regular <= 0)
        {
            return 0;
        }

        var periods = Math.Max(1, request.PeriodsPerYear);

        if (withholding is not null)
        {
            return await WithholdAsync(rule, withholding, request, election, regular, 0, others, cancellationToken);
        }

        var allowances = exemptions + (election is not null && decimal.TryParse(election.Value("Allowances"), NumberStyles.Integer, CultureInfo.InvariantCulture, out var count)
            ? count * (rule.AllowanceAmount ?? 0)
            : 0);

        return rule.Annualize
            ? await ComputeAsync(rule, Math.Max(0, (regular * periods) - allowances), cancellationToken) / periods
            : await ComputeAsync(rule, Math.Max(0, regular - (allowances / periods)), cancellationToken);
    }

    // A certificate read without what it claims, for pay taxed on its own.
    private static IncomeTaxElection WithoutAllowances(IncomeTaxElection election)
        => election is null
            ? null
            : new IncomeTaxElection
            {
                Jurisdiction = election.Jurisdiction,
                EffectiveFrom = election.EffectiveFrom,
                Values = election.Values.Where(value => value.Key.Split(':')[0] is not "Allowances" and not "Exemptions").ToDictionary(StringComparer.Ordinal),
            };

    private async Task<decimal> WithholdAsync(IncomeTaxRule rule, IIncomeTaxWithholdingMethod withholding, IncomeTaxRequest request, IncomeTaxElection election, decimal regular, decimal supplemental, IReadOnlyList<IncomeTaxLine> others, CancellationToken cancellationToken, int? periods = null)
        => Math.Max(0, await withholding.CalculateAsync(new IncomeTaxWithholdingContext
        {
            Rule = rule,
            Request = request,
            Election = election,
            Income = regular,
            SupplementalIncome = supplemental,
            PeriodsPerYear = Math.Max(1, periods ?? request.PeriodsPerYear),
            OtherTaxes = others,
            ComputeTableAsync = (key, amount, token) => ComputeTableAsync(rule, key, amount, token),
            LowestRateAsync = (key, token) => LowestRateAsync(rule, key, token),
            RateAtAsync = (key, amount, token) => RateAtAsync(rule, key, amount, token),
            AmountAtAsync = (key, amount, token) => AmountAtAsync(rule, key, amount, token),
        }, cancellationToken));

    private async Task<TaxTable> TableAsync(IncomeTaxRule rule, string key, CancellationToken cancellationToken)
    {
        var tableId = rule.Tables?.GetValueOrDefault(key);
        var table = string.IsNullOrEmpty(tableId) ? null : await _tables.FindByIdAsync(tableId, cancellationToken);

        return table ?? throw new InvalidOperationException(S["The income tax {0} names no tax table for {1}.", rule.TaxCode, key]);
    }

    // Works out one of a withholding method's tables as progressive brackets.
    private async Task<decimal> ComputeTableAsync(IncomeTaxRule rule, string key, decimal amount, CancellationToken cancellationToken)
    {
        var table = await TableAsync(rule, key, cancellationToken);
        var method = _methods.GetMethod(TaxCalculationMethodNames.Progressive) ?? throw new InvalidOperationException(S["Taxation's progressive calculation method is not there."]);

        return method.Compute(new TaxComputationRequest { TaxableBase = Math.Max(0, amount), Table = table }).TaxAmount;
    }

    // A table read as an amount: brackets, or the row's printed base amount and the row's rate on what is over its start.
    private async Task<decimal> AmountAtAsync(IncomeTaxRule rule, string key, decimal amount, CancellationToken cancellationToken)
    {
        var table = await TableAsync(rule, key, cancellationToken);

        return table.Rows.All(row => row.BaseAmount == 0)
            ? await ComputeTableAsync(rule, key, amount, cancellationToken)
            : table.Rows
                .Where(row => amount >= row.Minimum && (row.Maximum is null || amount < row.Maximum))
                .OrderBy(row => row.Minimum)
                .Select(row => row.BaseAmount + ((amount - row.Minimum) * row.Rate))
                .FirstOrDefault();
    }

    // The rate of a table's lowest bracket: credits are worked out at it.
    private async Task<decimal> LowestRateAsync(IncomeTaxRule rule, string key, CancellationToken cancellationToken)
        => (await TableAsync(rule, key, cancellationToken)).Rows.OrderBy(row => row.Minimum).Select(row => row.Rate).FirstOrDefault(rate => rate > 0);

    // The rate of the bracket an amount falls in: the marginal rate.
    private async Task<decimal> RateAtAsync(IncomeTaxRule rule, string key, decimal amount, CancellationToken cancellationToken)
        => (await TableAsync(rule, key, cancellationToken)).Rows
            .Where(row => amount > row.Minimum || (row.Minimum == 0 && amount >= 0))
            .OrderByDescending(row => row.Minimum)
            .Select(row => row.Rate)
            .FirstOrDefault();

    private async Task<decimal> ComputeAsync(IncomeTaxRule rule, decimal income, CancellationToken cancellationToken)
    {
        var method = _methods.GetMethod(rule.Method) ?? throw new InvalidOperationException(S["The income tax {0} names a calculation method that is not there: {1}.", rule.TaxCode, rule.Method]);
        var table = string.IsNullOrEmpty(rule.TaxTableId) ? null : await _tables.FindByIdAsync(rule.TaxTableId, cancellationToken);

        if (method.Inputs.HasFlag(TaxCalculationMethodInputs.TaxTable) && table is null)
        {
            throw new InvalidOperationException(S["The income tax {0} names a tax table that is not there.", rule.TaxCode]);
        }

        return method.Compute(new TaxComputationRequest
        {
            TaxableBase = income,
            Rate = rule.Rate / 100m,
            FixedAmount = rule.FixedAmount,
            Table = table,
        }).TaxAmount;
    }
}

/// <summary>
/// Keeps a Taxation tax table that income tax rules use from being deleted.
/// </summary>
public sealed class IncomeTaxRuleTableUsage : ITaxTableUsage
{
    private readonly IIncomeTaxRuleManager _rules;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="IncomeTaxRuleTableUsage"/> class.
    /// </summary>
    /// <param name="rules">The income tax rules.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public IncomeTaxRuleTableUsage(IIncomeTaxRuleManager rules, IStringLocalizer<IncomeTaxRuleTableUsage> stringLocalizer)
    {
        _rules = rules;
        S = stringLocalizer;
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<string>> GetUsagesAsync(TaxTable table, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(table);

        return [.. (await _rules.ListAsync(cancellationToken))
            .Where(rule => string.Equals(rule.TaxTableId, table.ItemId, StringComparison.OrdinalIgnoreCase)
                || (rule.Tables?.Values.Any(id => string.Equals(id, table.ItemId, StringComparison.OrdinalIgnoreCase)) ?? false))
            .Select(rule => S["the income tax rule {0}", rule.TaxCode].Value)];
    }
}

/// <summary>
/// Registers income tax rules and the built-in income tax provider.
/// </summary>
public static class IncomeTaxCoreServiceCollectionExtensions
{
    /// <summary>
    /// Registers the rules, the built-in provider, the tax categories every country has and the election fields of any
    /// jurisdiction, on top of Taxation's tables. Calling it twice adds nothing twice.
    /// </summary>
    /// <param name="services">The services.</param>
    /// <returns>The services.</returns>
    public static IServiceCollection AddIncomeTaxCore(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        if (services.Any(descriptor => descriptor.ServiceType == typeof(IncomeTaxMarker)))
        {
            return services;
        }

        services.AddSingleton<IncomeTaxMarker>();
        services.AddTaxTablesCore();
        services.TryAddScoped<IncomeTaxRuleStore>();
        services.TryAddScoped<IIncomeTaxRuleManager, IncomeTaxRuleManager>();
        services.TryAddScoped<ICatalogManager<IncomeTaxRule>>(serviceProvider => serviceProvider.GetRequiredService<IIncomeTaxRuleManager>());
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IIncomeTaxProvider, IncomeTaxRulesProvider>());
        services.TryAddEnumerable(ServiceDescriptor.Scoped<ITaxTableUsage, IncomeTaxRuleTableUsage>());
        services.TryAddScoped<IIncomeTaxRulesEndingService, IncomeTaxRulesEndingService>();

        // Any jurisdiction gets the usual withholding fields until a country pack gives its own form.
        services.AddElectionFieldSet(GenericElectionFields.Create());

        // The tax categories every country has; a country pack adds its own.
        services.AddIncomeTaxCategory(IncomeTaxCategories.IncomeTax, LocalizationSource.Create("Income tax", typeof(IncomeTaxCoreServiceCollectionExtensions)));
        services.AddIncomeTaxCategory(IncomeTaxCategories.SocialInsurance, LocalizationSource.Create("Social insurance (pensionable earnings)", typeof(IncomeTaxCoreServiceCollectionExtensions)));
        services.AddIncomeTaxCategory(IncomeTaxCategories.Unemployment, LocalizationSource.Create("Unemployment insurance (insurable earnings)", typeof(IncomeTaxCoreServiceCollectionExtensions)));

        return services;
    }

    private sealed class IncomeTaxMarker;
}
