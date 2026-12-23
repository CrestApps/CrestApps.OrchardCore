using CrestApps.OrchardCore.Agreements.Models;

namespace CrestApps.OrchardCore.Agreements.Services;

/// <summary>
/// Moves agreements through their states (plan M09 G): Draft, PendingSignature, Active, Suspended, Expired, Cancelled
/// and Renewed, by the moves the state machine allows; each move is told to the observers and audited.
/// </summary>
public interface IAgreementLifecycleService
{
    /// <summary>
    /// Moves an agreement to a state. Canceling one also cancels its renewal when that hasn't started yet, and each is told
    /// to the observers; a renewal that already started stays. Canceling a renewal that hasn't started turns off the
    /// automatic renewal of the agreement it renews, as an amendment of it, so it isn't made again
    /// (<see cref="AgreementCommandResult.NoLongerRenews"/>).
    /// </summary>
    /// <param name="agreementId">The agreement.</param>
    /// <param name="action">What to do.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The result.</returns>
    Task<AgreementCommandResult> ApplyAsync(string agreementId, AgreementAction action, CancellationToken cancellationToken = default);
}

/// <summary>
/// What a person or a workflow does to an agreement's state.
/// </summary>
public enum AgreementAction
{
    /// <summary>Draft to Active, or PendingSignature to Active when signed.</summary>
    Activate,

    /// <summary>Draft to PendingSignature.</summary>
    SendForSignature,

    /// <summary>PendingSignature to Active.</summary>
    Sign,

    /// <summary>Active to Suspended.</summary>
    Suspend,

    /// <summary>Suspended to Active.</summary>
    Resume,

    /// <summary>Active or Suspended to Cancelled.</summary>
    Cancel,
}

/// <summary>
/// The result of a command on an agreement.
/// </summary>
public sealed class AgreementCommandResult
{
    /// <summary>
    /// Gets or sets the agreement, as it is after the command.
    /// </summary>
    public Agreement Agreement { get; set; }

    /// <summary>
    /// Gets or sets the agreement the command made, such as the renewal.
    /// </summary>
    public Agreement Created { get; set; }

    /// <summary>
    /// Gets or sets the agreement that no longer renews on its own because the command canceled its renewal before that
    /// started; <see langword="null"/> when the command turned off no automatic renewal.
    /// </summary>
    public Agreement NoLongerRenews { get; set; }

    /// <summary>
    /// Gets the errors.
    /// </summary>
    public List<string> Errors { get; } = [];

    /// <summary>
    /// Gets whether the command succeeded.
    /// </summary>
    public bool Succeeded
        => Errors.Count == 0;

    /// <summary>
    /// Gets or sets whether the command failed only for now, as when someone else changed the agreement at the same time:
    /// the same command can succeed when it is tried again.
    /// </summary>
    public bool CanRetry { get; set; }

    /// <summary>
    /// Fails the result.
    /// </summary>
    /// <param name="error">Why.</param>
    /// <returns>The result.</returns>
    public AgreementCommandResult Fail(string error)
    {
        Errors.Add(error);

        return this;
    }
}

/// <summary>
/// Renews agreements (plan M09 D rule 7): a renewal is a new version linked to the old one, starting the day after it
/// ends, with the recurring lines' prices raised by the uplift; the old version becomes Renewed. An active agreement
/// renewed before its end stays active (in force) until its end and becomes Renewed the day after; an agreement is
/// renewed once.
/// </summary>
public interface IAgreementRenewalService
{
    /// <summary>
    /// Renews an agreement.
    /// </summary>
    /// <param name="agreementId">The agreement.</param>
    /// <param name="upliftPercent">The uplift, in percent; <see langword="null"/> uses the agreement's renewal policy.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The result, with the new version in <see cref="AgreementCommandResult.Created"/>.</returns>
    Task<AgreementCommandResult> RenewAsync(string agreementId, decimal? upliftPercent = null, CancellationToken cancellationToken = default);

    /// <summary>
    /// Works out the renewal of an agreement as <see cref="RenewAsync"/> would make it, without saving anything: the terms
    /// a renewal proposal starts from.
    /// </summary>
    /// <param name="agreementId">The agreement.</param>
    /// <param name="upliftPercent">The uplift, in percent; <see langword="null"/> uses the agreement's renewal policy.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The result, with the renewal, which isn't saved, in <see cref="AgreementCommandResult.Created"/>.</returns>
    Task<AgreementCommandResult> PrepareRenewalAsync(string agreementId, decimal? upliftPercent = null, CancellationToken cancellationToken = default);

    /// <summary>
    /// Renews an agreement with terms that were agreed already, such as those of a signed proposal: the renewal is saved as
    /// it is given, as the agreement's next version and in force from its own first day. Asking again with the same renewal
    /// changes nothing, also when it was canceled or suspended meanwhile: it is returned as it is.
    /// </summary>
    /// <param name="agreementId">The agreement.</param>
    /// <param name="renewal">The renewal, with its id, starting after the agreement ends.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The result, with the new version in <see cref="AgreementCommandResult.Created"/>.</returns>
    Task<AgreementCommandResult> RenewWithAsync(string agreementId, Agreement renewal, CancellationToken cancellationToken = default);

    /// <summary>
    /// Renews every agreement that renews on its own and has ended.
    /// </summary>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>How many were renewed.</returns>
    Task<int> RenewDueAsync(CancellationToken cancellationToken = default);
}

/// <summary>
/// Amends agreements (plan M09 C and D rule 8): a change is kept as a numbered amendment with what changed and why; usage
/// already counted never moves.
/// </summary>
public interface IAgreementAmendmentService
{
    /// <summary>
    /// Changes an agreement and keeps the amendment.
    /// </summary>
    /// <param name="agreementId">The agreement.</param>
    /// <param name="change">The change.</param>
    /// <param name="reason">Why.</param>
    /// <param name="effectiveDate">The day it takes effect, today or earlier; <see langword="null"/> for today.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The result.</returns>
    Task<AgreementCommandResult> AmendAsync(string agreementId, Action<Agreement> change, string reason, DateOnly? effectiveDate = null, CancellationToken cancellationToken = default);

    /// <summary>
    /// Lists an agreement's amendments, the latest first.
    /// </summary>
    /// <param name="agreementId">The agreement.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The amendments.</returns>
    Task<IReadOnlyList<AgreementAmendment>> ListAsync(string agreementId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Says in words what an amendment changed. Every page, report or message that shows an amendment uses this text.
    /// </summary>
    /// <param name="amendment">The amendment.</param>
    /// <param name="includeMoney">Whether the reader may see prices and costs
    /// (<see cref="AgreementsPermissions.ViewAgreementFinancials"/>); without them the recurring lines are left out too.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The changes.</returns>
    Task<IReadOnlyList<string>> DescribeAsync(AgreementAmendment amendment, bool includeMoney, CancellationToken cancellationToken = default);
}

/// <summary>
/// Tops up agreements' entitlements (plan M09 C): a purchase valid for some months, bought by hand or automatically once
/// per threshold and period. One with a price is charged by the billing feature (<see cref="IAgreementTopUpCharger"/>);
/// without one it fails, so priced hours are never given for free.
/// </summary>
public interface IAgreementTopUpService
{
    /// <summary>
    /// Buys a top-up, once for a request: the same request made again grants and charges nothing more.
    /// </summary>
    /// <param name="agreementId">The agreement.</param>
    /// <param name="entitlementId">The entitlement.</param>
    /// <param name="requestId">The id of the request, the same each time it is tried, such as one a form posts. It becomes
    /// the purchase's id.</param>
    /// <param name="amount">The amount, in the entitlement's unit; <see langword="null"/> uses its automatic top-up.</param>
    /// <param name="validMonths">How many months it is valid; <see langword="null"/> uses its automatic top-up.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The result.</returns>
    Task<AgreementCommandResult> TopUpAsync(string agreementId, string entitlementId, string requestId, decimal? amount = null, int? validMonths = null, CancellationToken cancellationToken = default);

    /// <summary>
    /// Buys the automatic top-ups an agreement's entitlements are due for: one per entitlement whose period's use passed
    /// its threshold, once per threshold and period.
    /// </summary>
    /// <param name="agreement">The agreement.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>How many were bought.</returns>
    Task<int> TopUpDueAsync(Agreement agreement, CancellationToken cancellationToken = default);
}

/// <summary>
/// Charges a top-up when it is bought, such as a billing feature for agreements making a billable item. When it fails,
/// the account manager is told.
/// </summary>
public interface IAgreementTopUpCharger
{
    /// <summary>
    /// Charges a top-up.
    /// </summary>
    /// <param name="agreement">The agreement.</param>
    /// <param name="entitlement">The entitlement.</param>
    /// <param name="purchase">The purchase.</param>
    /// <param name="price">The price.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>Why it failed, or <see langword="null"/>.</returns>
    Task<string> ChargeAsync(Agreement agreement, AgreementEntitlement entitlement, EntitlementPurchase purchase, decimal price, CancellationToken cancellationToken = default);
}
