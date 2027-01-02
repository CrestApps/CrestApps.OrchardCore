using CrestApps.Core.Services;
using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.Payroll.Services;
using Microsoft.Extensions.Logging;

namespace CrestApps.OrchardCore.Payroll.Core.Services;

/// <summary>
/// The default <see cref="IPayCodeStateRuleManager"/>.
/// </summary>
public sealed class PayCodeStateRuleManager : CatalogManager<PayCodeStateRule>, IPayCodeStateRuleManager
{
    private readonly PayCodeStateRuleStore _store;

    /// <summary>
    /// Initializes a new instance of the <see cref="PayCodeStateRuleManager"/> class.
    /// </summary>
    /// <param name="store">The store.</param>
    /// <param name="handlers">The handlers.</param>
    /// <param name="logger">The logger.</param>
    public PayCodeStateRuleManager(PayCodeStateRuleStore store, IEnumerable<ICatalogEntryHandler<PayCodeStateRule>> handlers, ILogger<CatalogManager<PayCodeStateRule>> logger)
        : base(store, handlers, logger)
    {
        _store = store;
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<PayCodeStateRule>> ListAsync(CancellationToken cancellationToken = default)
        => [.. await _store.GetAllAsync(cancellationToken)];

    /// <inheritdoc />
    public async Task<IReadOnlyList<PayCodeStateRule>> FindForAsync(PayCode code, DateOnly day, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(code);

        var own = code.GetPayrollSettings().TaxTreatment;

        return
        [
            .. (await ListAsync(cancellationToken))
                .Where(rule => rule.AppliesOn(day) && rule.AppliesTo(code) && !own.ContainsKey(rule.TreatmentKey()))
                .OrderBy(rule => rule.Jurisdiction, StringComparer.Ordinal)
                .ThenBy(rule => rule.Category, StringComparer.Ordinal),
        ];
    }
}
