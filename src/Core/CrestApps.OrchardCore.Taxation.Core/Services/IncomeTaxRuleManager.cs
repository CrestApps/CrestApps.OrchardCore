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
