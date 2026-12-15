using CrestApps.Core.Services;
using CrestApps.OrchardCore.Skills.Models;
using CrestApps.OrchardCore.Skills.Services;
using Microsoft.Extensions.Logging;

namespace CrestApps.OrchardCore.Skills.Core.Services;

/// <summary>
/// The default <see cref="IRequiredCertificationManager"/>.
/// </summary>
internal sealed class RequiredCertificationManager : CatalogManager<RequiredCertification>, IRequiredCertificationManager
{
    private readonly RequiredCertificationStore _store;

    public RequiredCertificationManager(
        RequiredCertificationStore store,
        IEnumerable<ICatalogEntryHandler<RequiredCertification>> handlers,
        ILogger<CatalogManager<RequiredCertification>> logger)
        : base(store, handlers, logger)
    {
        _store = store;
    }

    public async Task<RequiredCertification> FindByNameAsync(string name, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return null;
        }

        var requirement = await _store.FindByNameAsync(name, cancellationToken);

        if (requirement is not null)
        {
            await LoadAsync(requirement, cancellationToken);
        }

        return requirement;
    }

    public async Task<IReadOnlyList<RequiredCertification>> GetEnabledAsync(CancellationToken cancellationToken = default)
    {
        var requirements = await _store.GetEnabledAsync(cancellationToken);

        foreach (var requirement in requirements)
        {
            await LoadAsync(requirement, cancellationToken);
        }

        return requirements;
    }

    public async Task<(int Count, IReadOnlyList<RequiredCertification> Items)> SearchAsync(string search, int skip, int take, CancellationToken cancellationToken = default)
    {
        var page = await _store.SearchAsync(search, skip, take, cancellationToken);

        foreach (var requirement in page.Items)
        {
            await LoadAsync(requirement, cancellationToken);
        }

        return page;
    }
}
