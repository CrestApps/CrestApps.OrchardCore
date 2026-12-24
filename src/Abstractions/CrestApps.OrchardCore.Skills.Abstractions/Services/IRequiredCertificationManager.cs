using CrestApps.Core.Services;
using CrestApps.OrchardCore.Skills.Models;

namespace CrestApps.OrchardCore.Skills.Services;

/// <summary>
/// Manages the required certifications. Writes run the catalog handlers, which validate and stamp the records.
/// </summary>
public interface IRequiredCertificationManager : ICatalogManager<RequiredCertification>
{
    /// <summary>
    /// Finds the requirement with a name.
    /// </summary>
    /// <param name="name">The requirement name.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The requirement, or <see langword="null"/> when there is none.</returns>
    Task<RequiredCertification> FindByNameAsync(string name, CancellationToken cancellationToken = default);

    /// <summary>
    /// Lists the enabled requirements, by name.
    /// </summary>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The enabled requirements.</returns>
    Task<IReadOnlyList<RequiredCertification>> GetEnabledAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Returns a page of the requirements whose name contains a text, by name.
    /// </summary>
    /// <param name="search">The text, or <see langword="null"/> for every requirement.</param>
    /// <param name="skip">How many requirements to skip.</param>
    /// <param name="take">How many requirements to return.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>How many match, and the page.</returns>
    Task<(int Count, IReadOnlyList<RequiredCertification> Items)> SearchAsync(string search, int skip, int take, CancellationToken cancellationToken = default);
}
