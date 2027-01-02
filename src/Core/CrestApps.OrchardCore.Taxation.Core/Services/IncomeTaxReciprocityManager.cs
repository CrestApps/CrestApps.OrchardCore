using CrestApps.Core.Services;
using CrestApps.OrchardCore.Taxation.Models;
using CrestApps.OrchardCore.Taxation.Services;
using Microsoft.Extensions.Logging;

namespace CrestApps.OrchardCore.Taxation.Core.Services;

/// <summary>
/// The default <see cref="IIncomeTaxReciprocityManager"/>.
/// </summary>
public sealed class IncomeTaxReciprocityManager : CatalogManager<IncomeTaxReciprocity>, IIncomeTaxReciprocityManager
{
    private readonly IncomeTaxReciprocityStore _store;

    /// <summary>
    /// Initializes a new instance of the <see cref="IncomeTaxReciprocityManager"/> class.
    /// </summary>
    /// <param name="store">The store.</param>
    /// <param name="handlers">The handlers.</param>
    /// <param name="logger">The logger.</param>
    public IncomeTaxReciprocityManager(IncomeTaxReciprocityStore store, IEnumerable<ICatalogEntryHandler<IncomeTaxReciprocity>> handlers, ILogger<CatalogManager<IncomeTaxReciprocity>> logger)
        : base(store, handlers, logger)
    {
        _store = store;
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<IncomeTaxReciprocity>> ListAsync(CancellationToken cancellationToken = default)
        => [.. await _store.GetAllAsync(cancellationToken)];

    /// <inheritdoc />
    public async Task<IReadOnlySet<string>> GetStatesOfWorkAsync(CancellationToken cancellationToken = default)
        => (await ListAsync(cancellationToken)).Select(agreement => agreement.Work).ToHashSet(StringComparer.OrdinalIgnoreCase);
}
