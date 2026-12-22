using CrestApps.Core.Security;
using CrestApps.OrchardCore.Signatures.Models;

namespace CrestApps.OrchardCore.Invoicing.Models;

/// <summary>
/// Reads the acceptance of an estimate, whichever way it was kept.
/// </summary>
public static class EstimateAcceptanceExtensions
{
    /// <summary>
    /// Returns the evidence of an estimate's acceptance: <see cref="Estimate.AcceptanceEvidence"/>, or, for an estimate
    /// accepted before acceptances were kept that way, its <see cref="Estimate.Acceptance"/> read as evidence (the name
    /// typed, the time, the address as it was kept and the terms shown).
    /// </summary>
    /// <param name="estimate">The estimate.</param>
    /// <returns>The evidence, or <see langword="null"/> when the estimate was not accepted.</returns>
    public static AssentEvidence GetAcceptanceEvidence(this Estimate estimate)
    {
        ArgumentNullException.ThrowIfNull(estimate);

        if (estimate.AcceptanceEvidence is not null)
        {
            return estimate.AcceptanceEvidence;
        }

        if (estimate.Acceptance is not { } legacy)
        {
            return null;
        }

        return new AssentEvidence
        {
            Method = AssentMethod.Typed,
            SignerName = legacy.Name,
            TypedName = legacy.Name,
            SignerUserId = legacy.UserId,
            SignedUtc = legacy.AcceptedUtc,
            DocumentTitle = estimate.Number,
            ConsentText = legacy.TermsShown,
            Address = string.IsNullOrEmpty(legacy.IpAddress)
                ? null
                : new StoredRemoteAddress
                {
                    Mode = RemoteAddressStorageMode.PlainText,
                    Value = legacy.IpAddress,
                },
        };
    }

    /// <summary>
    /// Returns whether the customer's acceptance of an estimate is recorded.
    /// </summary>
    /// <param name="estimate">The estimate.</param>
    /// <returns><see langword="true"/> when it is.</returns>
    public static bool HasAcceptance(this Estimate estimate)
    {
        ArgumentNullException.ThrowIfNull(estimate);

        return estimate.AcceptanceEvidence is not null || estimate.Acceptance is not null;
    }
}
