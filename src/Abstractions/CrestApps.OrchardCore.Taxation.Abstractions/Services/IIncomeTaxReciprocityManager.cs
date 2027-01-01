using CrestApps.Core.Services;
using CrestApps.OrchardCore.Taxation.Models;

namespace CrestApps.OrchardCore.Taxation.Services;

/// <summary>
/// Manages the agreements between states not to tax each other's residents on wages, so their handlers run.
/// </summary>
public interface IIncomeTaxReciprocityManager : ICatalogManager<IncomeTaxReciprocity>
{
    /// <summary>
    /// Lists every agreement.
    /// </summary>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The agreements.</returns>
    Task<IReadOnlyList<IncomeTaxReciprocity>> ListAsync(CancellationToken cancellationToken = default);
}
