using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.PaymentAuthorizations.Models;
using CrestApps.OrchardCore.Signatures.Models;

namespace CrestApps.OrchardCore.PaymentAuthorizations.Services;

/// <summary>
/// Asks payers for authorizations, records what they sign, and says whether a charge is allowed. It charges nothing.
/// </summary>
/// <remarks>
/// <para>
/// <b>Who counts charges:</b> this service does. A module that is about to send a charge calls
/// <see cref="ReserveAsync"/>, which checks the authorization and counts the charge in one step, and sends the charge only
/// when the reservation succeeded. <see cref="GetActiveForAsync"/> only looks: two callers that look at once can both see
/// the last charge of a period free, so never charge on its answer alone.
/// </para>
/// <para>
/// A charge matches only an active authorization of the same payer, on a rail a module registers, for the same saved
/// method, the same currency, an amount of at most the maximum, a source it covers, today, and a period with a charge
/// left. Anything missing or unknown matches nothing.
/// </para>
/// <para>
/// The service trusts its caller: check the user's permission first. The calls that change something save the caller's
/// session, so make your own changes first, and read your own records again before you change them after the call: the
/// session no longer knows what it read before, and saving that would add a second document.
/// </para>
/// </remarks>
public interface IPaymentAuthorizationService
{
    /// <summary>
    /// Writes the text of the authorization and asks the payer to sign it, through a signature request. The
    /// authorization waits until they do.
    /// </summary>
    /// <param name="request">Who pays, how, what for and who signs.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>The authorization and its signing link, or what is wrong.</returns>
    Task<PaymentAuthorizationResult> RequestAsync(PaymentAuthorizationCreate request, CancellationToken cancellationToken = default);

    /// <summary>
    /// Writes down that a signing link is about to be shown to someone other than the signer, such as the member of staff
    /// who sends it by hand. Call it before you show <see cref="PaymentAuthorizationResult.SignUrl"/>, and don't show the
    /// link when it fails: whoever has the link can sign, so the authorization has to say who had it.
    /// </summary>
    /// <param name="authorizationId">The authorization.</param>
    /// <param name="userId">The user the link is shown to.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns><see langword="false"/> when there is no such authorization.</returns>
    /// <exception cref="InvalidOperationException">The authorization is being changed; try again.</exception>
    Task<bool> RecordLinkShownAsync(string authorizationId, string userId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Makes the authorization of a signed request active. Safe to call again: an authorization that is active, revoked,
    /// ended or gone stays as it is.
    /// </summary>
    /// <param name="signed">The signed request.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>The authorization, and whether this call granted it.</returns>
    /// <exception cref="InvalidOperationException">The authorization is being changed; try again.</exception>
    Task<PaymentAuthorizationResult> RecordAsync(SignatureRequest signed, CancellationToken cancellationToken = default);

    /// <summary>
    /// Closes the authorization of a request that was declined or revoked. An authorization already granted stays.
    /// </summary>
    /// <param name="closed">The declined or revoked request.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>The authorization, and whether this call closed it.</returns>
    /// <exception cref="InvalidOperationException">The authorization is being changed; try again.</exception>
    Task<PaymentAuthorizationResult> RecordNotSignedAsync(SignatureRequest closed, CancellationToken cancellationToken = default);

    /// <summary>
    /// Revokes an authorization at once: from then on no charge matches it, and it never becomes active again. One that
    /// still waits is withdrawn: its signature request is closed first, so its signing link no longer works, and when that
    /// fails nothing changes and the result says so. One that was signed at that very moment is revoked instead.
    /// </summary>
    /// <param name="revoke">Which one, who revokes it and why.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>The authorization, or what is wrong.</returns>
    Task<PaymentAuthorizationResult> RevokeAsync(PaymentAuthorizationRevoke revoke, CancellationToken cancellationToken = default);

    /// <summary>
    /// Finds an authorization, whatever its state.
    /// </summary>
    /// <param name="authorizationId">The id.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>The authorization, or <see langword="null"/>.</returns>
    Task<PaymentAuthorization> FindAsync(string authorizationId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Lists the authorizations of payers, the newest first, whatever their state.
    /// </summary>
    /// <param name="payers">The payers.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>The authorizations.</returns>
    Task<IReadOnlyList<PaymentAuthorization>> ListForPayersAsync(IEnumerable<PartyRef> payers, CancellationToken cancellationToken = default);

    /// <summary>
    /// Looks for an authorization that allows a charge today, without counting it. Use it to show whether a payment can be
    /// automatic, or to plan one. Reserve before you charge.
    /// </summary>
    /// <param name="charge">The charge.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>The authorization, the one with the narrowest scope first, or <see langword="null"/>.</returns>
    Task<PaymentAuthorization> GetActiveForAsync(PaymentAuthorizationQuery charge, CancellationToken cancellationToken = default);

    /// <summary>
    /// Checks a charge and counts it against the authorization, in one step no other caller can come between. Call it
    /// right before the charge is sent, and send the charge only when it succeeded. The charge counts on the day it is
    /// reserved, also when the bank settles it later.
    /// </summary>
    /// <param name="charge">The charge.</param>
    /// <param name="chargeKey">
    /// The caller's key of the charge, unique across modules, such as <c>Invoicing:{paymentId}</c>, and at most
    /// <see cref="PaymentAuthorizationsConstants.MaxChargeKeyLength"/> characters. A second attempt at the same charge
    /// uses the same key and counts once. An attempt in a later period counts in that period instead, and fails when none
    /// is left there. It also fails when the authorization was revoked or ended meanwhile, or when the amount differs.
    /// </param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>The reservation. <see cref="PaymentAuthorizationReservation.Succeeded"/> says whether to charge.</returns>
    Task<PaymentAuthorizationReservation> ReserveAsync(PaymentAuthorizationQuery charge, string chargeKey, CancellationToken cancellationToken = default);

    /// <summary>
    /// Gives a reserved charge back, so it no longer counts. Only for a charge that certainly was never sent: a charge
    /// that was refused, returned or refunded, or whose outcome isn't known, still counts.
    /// </summary>
    /// <param name="authorizationId">The authorization it was reserved on.</param>
    /// <param name="chargeKey">The key it was reserved with.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>Whether it was given back.</returns>
    Task<bool> ReleaseAsync(string authorizationId, string chargeKey, CancellationToken cancellationToken = default);
}
