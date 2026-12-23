using CrestApps.OrchardCore.Agreements.Models;
using CrestApps.OrchardCore.Agreements.Services;

namespace CrestApps.OrchardCore.Agreements.Core.Services;

/// <summary>
/// Follows an agreement through its renewals by <see cref="Agreement.RenewedById"/> and
/// <see cref="Agreement.ParentAgreementId"/>.
/// </summary>
internal sealed class AgreementVersionService : IAgreementVersionService
{
    // More renewals than any agreement has; it stops a chain imported as a loop.
    private const int MaxVersions = 200;

    private readonly AgreementStore _store;

    public AgreementVersionService(AgreementStore store)
    {
        _store = store;
    }

    /// <inheritdoc/>
    public async Task<Agreement> FindVersionAtAsync(string agreementId, DateTime utc, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrEmpty(agreementId) || await _store.FindByIdAsync(agreementId, cancellationToken) is not { } agreement)
        {
            return null;
        }

        for (var version = 0; version < MaxVersions; version++)
        {
            if (string.IsNullOrEmpty(agreement.RenewedById)
                || agreement.EndDate is not { } end
                || AgreementPeriods.DayOf(agreement, utc) <= end
                || await _store.FindByIdAsync(agreement.RenewedById, cancellationToken) is not { } renewal)
            {
                break;
            }

            agreement = renewal;
        }

        return agreement;
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyList<string>> ListIdsAsync(Agreement agreement, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(agreement);

        var ids = new List<string> { agreement.ItemId };
        var parentId = agreement.ParentAgreementId;

        while (!string.IsNullOrEmpty(parentId) && ids.Count < MaxVersions && !ids.Contains(parentId, StringComparer.Ordinal))
        {
            ids.Add(parentId);
            parentId = (await _store.FindByIdAsync(parentId, cancellationToken))?.ParentAgreementId;
        }

        return ids;
    }
}
