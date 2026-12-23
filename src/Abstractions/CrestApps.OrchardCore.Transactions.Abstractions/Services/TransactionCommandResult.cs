using CrestApps.OrchardCore.Transactions.Models;

namespace CrestApps.OrchardCore.Transactions.Services;

/// <summary>
/// The outcome of an <see cref="ITransactionCommandService"/> command.
/// </summary>
public sealed class TransactionCommandResult
{
    /// <summary>
    /// Gets a value indicating whether the command succeeded, meaning no error was reported.
    /// </summary>
    public bool Succeeded
        => Errors.Count == 0;

    /// <summary>
    /// Gets or sets the transaction as it stands after the command, or <see langword="null"/> when no transaction has
    /// the identifier the command was given.
    /// </summary>
    public Transaction Transaction { get; set; }

    /// <summary>
    /// Gets or sets the timeline event the command recorded, such as the recorded payment or the adjustment, when it
    /// recorded one.
    /// </summary>
    public TransactionEvent Event { get; set; }

    /// <summary>
    /// Gets the refunds <see cref="ITransactionCommandService.RefundAsync"/> requested, newest payment first, with the
    /// status each one reached.
    /// </summary>
    public IList<PaymentRefund> Refunds { get; } = [];

    /// <summary>
    /// Gets or sets how a charge of a saved payment method ended, for
    /// <see cref="ITransactionCommandService.ChargeSavedPaymentMethodAsync"/>. Every other command leaves it
    /// <see cref="SavedPaymentMethodChargeStatus.NotCharged"/>.
    /// </summary>
    public SavedPaymentMethodChargeStatus ChargeStatus { get; set; }

    /// <summary>
    /// Gets or sets the part of a payment that was not recorded because it was more than what the transaction still
    /// owed, in the transaction's currency. The caller decides what becomes of it, for example the payer's credit.
    /// </summary>
    public decimal UnappliedAmount { get; set; }

    /// <summary>
    /// Gets or sets the money added to the payer's customer credit by the command: the part of a payment above what was
    /// owed, when the payment asked for it (<see cref="TransactionPaymentRequest.CreditExcess"/>).
    /// </summary>
    public decimal CreditedAmount { get; set; }

    /// <summary>
    /// Gets the reasons the command was refused or did not fully succeed, ready to show to the person who asked.
    /// </summary>
    public IList<string> Errors { get; } = [];

    /// <summary>
    /// Gets what the person who asked should know about a command that succeeded, such as customer credit that will be
    /// changed a moment later because its balance was busy.
    /// </summary>
    public IList<string> Warnings { get; } = [];

    /// <summary>
    /// Gets or sets what can be done about a charge that was not taken, one of
    /// <see cref="CrestApps.OrchardCore.Payments.PaymentFailureKinds"/> or a provider's own kind, when the provider said.
    /// </summary>
    public string FailureKind { get; set; }

    /// <summary>
    /// Gets or sets the payment attempt still in flight, when <see cref="ChargeStatus"/> is
    /// <see cref="SavedPaymentMethodChargeStatus.Pending"/> because one is.
    /// </summary>
    public PaymentAttempt InFlightAttempt { get; set; }

    /// <summary>
    /// Gets or sets the payment that kept a charge from being made although it is not in flight: one the payer opened in
    /// their browser and may still be finishing, or one that couldn't be checked or closed at the provider. Nothing was
    /// charged, and the charge can be tried again.
    /// </summary>
    public PaymentAttempt BlockingAttempt { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether nothing was charged because the payment method is being checked again
    /// (<see cref="SavedPaymentMethod.IsSuspended"/>). The charge can be tried again.
    /// </summary>
    public bool IsMethodSuspended { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the charge that is reported was made before: it was finished, or is still
    /// waited for, and the payment method the command was given was not charged.
    /// </summary>
    public bool IsEarlierPayment { get; set; }

    /// <summary>
    /// Adds an error to the result.
    /// </summary>
    /// <param name="message">The message to show.</param>
    /// <returns>The same result, so calls can be chained.</returns>
    public TransactionCommandResult Fail(string message)
    {
        Errors.Add(message);

        return this;
    }
}
