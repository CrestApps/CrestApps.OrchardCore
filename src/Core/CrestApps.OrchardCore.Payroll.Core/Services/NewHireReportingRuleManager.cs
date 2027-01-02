using CrestApps.Core.Services;
using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.Payroll.Services;
using Microsoft.Extensions.Logging;

namespace CrestApps.OrchardCore.Payroll.Core.Services;

/// <summary>
/// The default <see cref="INewHireReportingRuleManager"/>.
/// </summary>
public sealed class NewHireReportingRuleManager : CatalogManager<NewHireReportingRule>, INewHireReportingRuleManager
{
    private readonly NewHireReportingRuleStore _store;

    /// <summary>
    /// Initializes a new instance of the <see cref="NewHireReportingRuleManager"/> class.
    /// </summary>
    /// <param name="store">The store.</param>
    /// <param name="handlers">The handlers.</param>
    /// <param name="logger">The logger.</param>
    public NewHireReportingRuleManager(NewHireReportingRuleStore store, IEnumerable<ICatalogEntryHandler<NewHireReportingRule>> handlers, ILogger<CatalogManager<NewHireReportingRule>> logger)
        : base(store, handlers, logger)
    {
        _store = store;
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<NewHireReportingRule>> ListAsync(CancellationToken cancellationToken = default)
        => [.. await _store.GetAllAsync(cancellationToken)];
}
