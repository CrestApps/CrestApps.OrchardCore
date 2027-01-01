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
/// The built-in income tax provider: the income tax rules in effect on the pay date, worked out with Taxation's
/// calculation methods over its tax tables, or with a country pack's withholding method. A rule applies when the payer
/// is registered in the jurisdiction that collects it, it is for the kind of income, and, for a jurisdiction below a
/// country (with a dash, such as US-CA or CA-ON), the person is in it (home or work). A tax that may be owed and can't be
/// worked out (its rule ended, its table or the payer's rate is missing, where the person is isn't known, or a country
/// pack covers it and there is no rule) comes back as a problem. A rule never applies to a person in one of its excepted jurisdictions. Contributions
/// and flat taxes are worked out first, then withholding methods that give credits for them, then the shares of other
/// taxes (such as an employer's share), and the lines come back in jurisdiction and tax code order.
/// </summary>
public sealed partial class IncomeTaxRulesProvider : IIncomeTaxProvider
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
    private readonly IncomeTaxCoverageOptions _coverageOptions;
    private readonly IIncomeTaxCoverageManager _coverage;
    private readonly IncomeTaxElectionOptions _registeredElections;
    private readonly IIncomeTaxCertificateManager _certificates;
    private readonly IIncomeTaxReciprocityManager _reciprocity;

    // Read once for all the pays worked out in a scope.
    private IReadOnlyList<IncomeTaxCoverage> _expected;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="IncomeTaxRulesProvider"/> class.
    /// </summary>
    /// <param name="rules">The rules.</param>
    /// <param name="methods">The calculation methods.</param>
    /// <param name="tables">The tax tables.</param>
    /// <param name="withholdingMethods">The withholding methods country packs add.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    /// <param name="coverageOptions">The countries whose pack is on, or <see langword="null"/>.</param>
    /// <param name="elections">The election fields modules register, or <see langword="null"/>.</param>
    /// <param name="reciprocity">The agreements between states not to tax each other's residents, or <see langword="null"/>.</param>
    /// <param name="coverage">The taxes the site is expected to have rules for, or <see langword="null"/>.</param>
    /// <param name="certificates">The withholding certificates, for claims that end by themselves, or <see langword="null"/>.</param>
    public IncomeTaxRulesProvider(
        IIncomeTaxRuleManager rules,
        ITaxCalculationMethodProvider methods,
        INamedCatalog<TaxTable> tables,
        IEnumerable<IIncomeTaxWithholdingMethod> withholdingMethods,
        IStringLocalizer<IncomeTaxRulesProvider> stringLocalizer,
        IOptions<IncomeTaxCoverageOptions> coverageOptions = null,
        IOptions<IncomeTaxElectionOptions> elections = null,
        IIncomeTaxReciprocityManager reciprocity = null,
        IIncomeTaxCoverageManager coverage = null,
        IIncomeTaxCertificateManager certificates = null)
    {
        _rules = rules;
        _methods = methods;
        _tables = tables;
        _withholdingMethods = withholdingMethods;
        _coverageOptions = coverageOptions?.Value ?? new IncomeTaxCoverageOptions();
        _registeredElections = elections?.Value ?? new IncomeTaxElectionOptions();
        _reciprocity = reciprocity;
        _coverage = coverage;
        _certificates = certificates;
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

        request = await EndExemptionsAsync(request, result, cancellationToken);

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
}
