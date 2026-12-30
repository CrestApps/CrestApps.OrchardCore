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
