namespace CrestApps.OrchardCore.PaymentAuthorizations;

/// <summary>
/// The names other modules and recipes use to reach Payment Authorizations.
/// </summary>
public static class PaymentAuthorizationsConstants
{
    /// <summary>
    /// The YesSql collection of the authorizations, their uses and their audit entries.
    /// </summary>
    public const string CollectionName = "PaymentAuthorizations";

    /// <summary>
    /// The kind of a payment authorization in a <see cref="Records.RecordRef"/>.
    /// </summary>
    public const string RecordKind = "PaymentAuthorization";

    /// <summary>
    /// The settings group.
    /// </summary>
    public const string SettingsGroupId = "payment-authorizations";

    /// <summary>
    /// The recipe step that sets the texts and the settings.
    /// </summary>
    public const string SettingsRecipeStep = "PaymentAuthorizationSettings";

    /// <summary>
    /// The group of the module's e-mails.
    /// </summary>
    public const string EmailGroup = "Payment authorizations";

    /// <summary>
    /// The path of the page where payers see their authorizations.
    /// </summary>
    public const string MyAuthorizationsPath = "~/payment-authorizations";

    /// <summary>
    /// Gets the path of the page where a payer reads, signs or revokes one authorization. Other modules link to it with this
    /// path: a link by the name of the route has no address without the area of this module.
    /// </summary>
    /// <param name="authorizationId">The ID of the authorization.</param>
    public static string GetMyAuthorizationPath(string authorizationId)
        => $"{MyAuthorizationsPath}/{Uri.EscapeDataString(authorizationId)}";

    /// <summary>
    /// The longest charge key.
    /// </summary>
    public const int MaxChargeKeyLength = 128;

    /// <summary>
    /// The longest reference of a saved payment method.
    /// </summary>
    public const int MaxMethodReferenceLength = 128;

    /// <summary>
    /// The feature ids.
    /// </summary>
    public static class Features
    {
        /// <summary>
        /// The Payment Authorizations feature.
        /// </summary>
        public const string PaymentAuthorizations = "CrestApps.OrchardCore.PaymentAuthorizations";
    }

    /// <summary>
    /// The payment rails that are always there. Another module adds its own with <c>AddPaymentAuthorizationRail</c>.
    /// </summary>
    public static class Rails
    {
        /// <summary>
        /// Debits of a bank account.
        /// </summary>
        public const string BankDebit = "BankDebit";

        /// <summary>
        /// Charges of a saved card.
        /// </summary>
        public const string Card = "Card";
    }

    /// <summary>
    /// The kinds of e-mail.
    /// </summary>
    public static class EmailKinds
    {
        /// <summary>
        /// The payer's copy of an authorization they granted.
        /// </summary>
        public const string Copy = "PaymentAuthorizationCopy";

        /// <summary>
        /// The copy for the payer's billing contact and the people who manage its billing, when someone else signed.
        /// </summary>
        public const string PayerCopy = "PaymentAuthorizationPayerCopy";

        /// <summary>
        /// The confirmation that an authorization was revoked.
        /// </summary>
        public const string Revoked = "PaymentAuthorizationRevoked";
    }

    /// <summary>
    /// The types of notification users choose from.
    /// </summary>
    public static class NotificationTypes
    {
        /// <summary>
        /// An authorization was granted or revoked.
        /// </summary>
        public const string Changed = "PaymentAuthorizationChanged";
    }

    /// <summary>
    /// The route names.
    /// </summary>
    public static class RouteNames
    {
        /// <summary>
        /// The payer's list of authorizations.
        /// </summary>
        public const string MyAuthorizations = "MyPaymentAuthorizations";

        /// <summary>
        /// One of the payer's authorizations.
        /// </summary>
        public const string MyAuthorization = "MyPaymentAuthorization";
    }
}
