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
/// Tells the modules that listen that an income tax rule was added or changed.
/// </summary>
public sealed class IncomeTaxRuleObserversHandler : CatalogEntryHandlerBase<IncomeTaxRule>
{
    private readonly Lazy<IEnumerable<IIncomeTaxRuleObserver>> _observers;

    /// <summary>
    /// Initializes a new instance of the <see cref="IncomeTaxRuleObserversHandler"/> class.
    /// </summary>
    /// <param name="observers">The observers: one can use the rule manager, which has this handler, so observers
    /// are resolved when a rule is saved.</param>
    public IncomeTaxRuleObserversHandler(Lazy<IEnumerable<IIncomeTaxRuleObserver>> observers)
    {
        _observers = observers;
    }

    /// <inheritdoc />
    public override Task CreatedAsync(CreatedContext<IncomeTaxRule> context, CancellationToken cancellationToken = default)
        => TellAsync(context.Model, added: true, cancellationToken);

    /// <inheritdoc />
    public override Task UpdatedAsync(UpdatedContext<IncomeTaxRule> context, CancellationToken cancellationToken = default)
        => TellAsync(context.Model, added: false, cancellationToken);

    private async Task TellAsync(IncomeTaxRule rule, bool added, CancellationToken cancellationToken)
    {
        foreach (var observer in _observers.Value)
        {
            await observer.SavedAsync(rule, added, cancellationToken);
        }
    }
}
