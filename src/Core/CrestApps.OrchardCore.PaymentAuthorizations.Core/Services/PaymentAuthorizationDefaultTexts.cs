namespace CrestApps.OrchardCore.PaymentAuthorizations.Core.Services;

/// <summary>
/// The built-in texts of the bank debit and card rails. They are drafts: a site reviews them with its attorney and saves
/// its own in the settings. Raise the version of a text with every change here.
/// </summary>
public static class PaymentAuthorizationDefaultTexts
{
    /// <summary>
    /// The version of <see cref="BankDebit"/>.
    /// </summary>
    public const int BankDebitVersion = 1;

    /// <summary>
    /// The version of <see cref="Card"/>.
    /// </summary>
    public const int CardVersion = 1;

    /// <summary>
    /// The draft for debits of a bank account.
    /// </summary>
    public const string BankDebit = """
        {% comment %} DRAFT: review this text with your attorney before you ask anyone to sign it. {% endcomment %}
        {{ Payer.Name }} authorizes {{ Company.Name }} to debit the {% if IsBusiness %}business{% else %}consumer{% endif %} bank account described below by electronic funds transfer, and, if necessary, to correct a debit made in error.

        Account: {{ Method.Label }}{% if Method.Last4 != "" %}, ending in {{ Method.Last4 }}{% endif %}
        Covers: {{ Covers }}
        Amount: up to {{ MaxAmount }} for each debit
        How often: {{ Frequency }}
        First day: {{ StartDate }}
        Last day: {% if EndDate != "" %}{{ EndDate }}{% else %}until this authorization is revoked{% endif %}

        {% if IsBusiness %}The person who signs confirms that the account belongs to {{ Payer.Name }}, that it was opened for business purposes, and that they may authorize debits to it.{% else %}The person who signs confirms that they own this account, or may authorize debits to it.{% endif %}

        This authorization stays in effect until its last day or until it is revoked. {{ RevocationInstructions }} A debit that was already sent to the bank may not be stoppable.

        A copy of this authorization is sent to the person who signs. Please keep it.
        """;

    /// <summary>
    /// The draft for charges of a saved card.
    /// </summary>
    public const string Card = """
        {% comment %} DRAFT: review this text with your attorney before you ask anyone to sign it. {% endcomment %}
        {{ Payer.Name }} authorizes {{ Company.Name }} to charge the saved card described below.

        Card: {{ Method.Label }}{% if Method.Last4 != "" %}, ending in {{ Method.Last4 }}{% endif %}
        Covers: {{ Covers }}
        Amount: up to {{ MaxAmount }} for each charge
        How often: {{ Frequency }}
        First day: {{ StartDate }}
        Last day: {% if EndDate != "" %}{{ EndDate }}{% else %}until this authorization is revoked{% endif %}

        The person who signs confirms that they own this card, or may authorize charges to it.

        This authorization stays in effect until its last day or until it is revoked. {{ RevocationInstructions }} A charge that was already sent may not be stoppable.

        A copy of this authorization is sent to the person who signs. Please keep it.
        """;
}
