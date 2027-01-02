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

    /// <summary>
    /// Gets the states that leave the tax on the wages of some nonresidents to their home state, whatever the days of the
    /// agreement: those whose certificate asks for a certificate of nonresidence.
    /// </summary>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The states.</returns>
    Task<IReadOnlySet<string>> GetStatesOfWorkAsync(CancellationToken cancellationToken = default);
}
