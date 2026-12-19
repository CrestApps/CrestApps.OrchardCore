using CrestApps.Core.Services;
using CrestApps.OrchardCore.Agreements.Models;

namespace CrestApps.OrchardCore.Agreements.Services;

/// <summary>
/// Manages agreement types.
/// </summary>
public interface IAgreementTypeManager : ICatalogManager<AgreementType>
{
}

/// <summary>
/// Makes new agreements from agreement types.
/// </summary>
public interface IAgreementTypeService
{
    /// <summary>
    /// Starts a new agreement from a type: its kind, term, rounding, currency, entitlements, coverage, additions and
    /// renewal policy, copied so later changes to the type don't change it. The agreement isn't saved.
    /// </summary>
    /// <param name="typeId">The type.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The new agreement, or <see langword="null"/> when the type isn't found.</returns>
    Task<Agreement> NewFromTypeAsync(string typeId, CancellationToken cancellationToken = default);
}
