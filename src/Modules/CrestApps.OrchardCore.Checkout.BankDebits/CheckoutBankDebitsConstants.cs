namespace CrestApps.OrchardCore.Checkout.BankDebits;

/// <summary>
/// Names used by the payment of balances from bank accounts.
/// </summary>
public static class CheckoutBankDebitsConstants
{
    /// <summary>
    /// The key of the payment provider. It is stored on payments and saved payment methods.
    /// </summary>
    public const string ProviderKey = "BankDebit";

    /// <summary>
    /// The kind of source a disbursement names when it refunds a bank debit. Its source ID is the ID of the debit.
    /// </summary>
    public const string RefundSourceKind = "BankDebitRefund";

    /// <summary>
    /// The name of the browser value that says which saved bank account pays. It holds the ID of the saved payment method.
    /// </summary>
    public const string PaymentMethodDataKey = "bankPaymentMethodId";

    /// <summary>
    /// The kind of payment issue for an authorization that names another bank account than the one it is linked to.
    /// </summary>
    public const string AuthorizationMismatchIssueKind = "BankAuthorizationMismatch";

    /// <summary>
    /// The feature IDs.
    /// </summary>
    public static class Features
    {
        /// <summary>
        /// Payment of invoices and other balances from a bank account.
        /// </summary>
        public const string Area = "CrestApps.OrchardCore.Checkout.BankDebits";
    }

    /// <summary>
    /// The names of the storefront routes.
    /// </summary>
    public static class RouteNames
    {
        /// <summary>
        /// The bank accounts of a party the signed-in person pays for.
        /// </summary>
        public const string BankAccounts = "PartyBankAccounts";

        /// <summary>
        /// The page that allows payments from one bank account.
        /// </summary>
        public const string Authorize = "PartyBankAccountAuthorize";
    }
}
