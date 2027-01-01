using CrestApps.Core.Services;
using CrestApps.OrchardCore.Payroll.LocalTaxes.Models;
using CrestApps.OrchardCore.Payroll.LocalTaxes.Services;
using Microsoft.Extensions.Logging;

namespace CrestApps.OrchardCore.Payroll.LocalTaxes.Services;

/// <summary>
/// The default <see cref="ILocalTaxCodeRuleManager"/>.
/// </summary>
public sealed class LocalTaxCodeRuleManager : CatalogManager<LocalTaxCodeRule>, ILocalTaxCodeRuleManager
{
    private readonly LocalTaxCodeRuleStore _store;

    /// <summary>
    /// Initializes a new instance of the <see cref="LocalTaxCodeRuleManager"/> class.
    /// </summary>
    /// <param name="store">The store.</param>
    /// <param name="handlers">The handlers.</param>
    /// <param name="logger">The logger.</param>
    public LocalTaxCodeRuleManager(LocalTaxCodeRuleStore store, IEnumerable<ICatalogEntryHandler<LocalTaxCodeRule>> handlers, ILogger<CatalogManager<LocalTaxCodeRule>> logger)
        : base(store, handlers, logger)
    {
        _store = store;
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<LocalTaxCodeRule>> ListAsync(CancellationToken cancellationToken = default)
        => [.. await _store.GetAllAsync(cancellationToken)];

    /// <inheritdoc />
    public async Task<IReadOnlyList<LocalTaxCodeRule>> FindForAsync(DateOnly day, CancellationToken cancellationToken = default)
        => [.. (await ListAsync(cancellationToken)).Where(rule => rule.AppliesOn(day)).OrderBy(rule => rule.Jurisdiction, StringComparer.Ordinal)];
}
