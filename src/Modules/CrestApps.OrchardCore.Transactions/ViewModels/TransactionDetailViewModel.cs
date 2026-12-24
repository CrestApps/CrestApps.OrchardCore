using CrestApps.OrchardCore.Transactions.Models;

namespace CrestApps.OrchardCore.Transactions.ViewModels;

/// <summary>
/// The view model for the transaction detail screen, shared by the administration and customer views.
/// </summary>
public class TransactionDetailViewModel
{
    /// <summary>
    /// Gets or sets the transaction being displayed.
    /// </summary>
    public Transaction Transaction { get; set; }

    /// <summary>
    /// Gets or sets the display name of the transaction owner, when it could be resolved.
    /// </summary>
    public string OwnerName { get; set; }

    /// <summary>
    /// Gets or sets the name of the party that owes the transaction (an account, a customer, a user), when it could be
    /// resolved.
    /// </summary>
    public string PayerName { get; set; }

    /// <summary>
    /// Gets or sets what the transaction paid for, such as an order, as its module names and links it, or
    /// <see langword="null"/> when no module describes it.
    /// </summary>
    public CrestApps.OrchardCore.Checkout.Services.CheckoutReferenceDescription Reference { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the current user may manage the transaction (send reminders,
    /// record payments, and cancel it).
    /// </summary>
    public bool CanManage { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether payment reminders can be sent. This is <c>true</c> only when
    /// the Transaction Reminders feature is enabled.
    /// </summary>
    public bool CanSendReminder { get; set; }

    public bool ShowReceipts { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the payer can hold customer credit, which needs the Customers Store Credit
    /// feature and a payer that is a user or a customer record.
    /// </summary>
    public bool CanHoldCredit { get; set; }

    /// <summary>
    /// Gets or sets the payer's customer credit in the transaction's currency, when they can hold credit.
    /// </summary>
    public decimal CreditBalance { get; set; }

    /// <summary>
    /// Gets or sets the payment method the scheduled charge would be made to now, or <see langword="null"/> when no charge is
    /// scheduled or the payer keeps none that can be charged.
    /// </summary>
    public string ScheduledChargePaymentMethod { get; set; }
}
