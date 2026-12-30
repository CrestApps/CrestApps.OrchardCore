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
