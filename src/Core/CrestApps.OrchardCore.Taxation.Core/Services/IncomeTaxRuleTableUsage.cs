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
