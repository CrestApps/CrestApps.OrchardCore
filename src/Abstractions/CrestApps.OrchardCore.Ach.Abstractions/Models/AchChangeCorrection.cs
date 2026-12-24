namespace CrestApps.OrchardCore.Ach.Models;

/// <summary>
/// What a notification of change corrects. A value left <see langword="null"/> is not changed.
/// </summary>
public sealed record AchChangeCorrection
{
    /// <summary>
    /// Gets the corrected routing number (C02, C03, C07).
    /// </summary>
    public string RoutingNumber { get; init; }

    /// <summary>
    /// Gets the corrected account number (C01, C03, C06, C07).
    /// </summary>
    public string AccountNumber { get; init; }

    /// <summary>
    /// Gets the corrected transaction code (C05, C06, C07).
    /// </summary>
    public string TransactionCode { get; init; }

    /// <summary>
    /// Gets the corrected kind of account, from the corrected transaction code, or <see langword="null"/> when the
    /// code is not one of a checking or savings account.
    /// </summary>
    public AchAccountType? AccountType
        => TransactionCode is null ? null : AchTransactionCodes.AccountTypeOf(TransactionCode);

    /// <summary>
    /// Gets the corrected receiver's name (C04).
    /// </summary>
    public string IndividualName { get; init; }

    /// <summary>
    /// Gets the corrected foreign receiving bank identification (C08).
    /// </summary>
    public string ReceivingDfiIdentification { get; init; }

    /// <summary>
    /// Gets the corrected receiver's id (C09).
    /// </summary>
    public string IndividualId { get; init; }

    /// <summary>
    /// Gets the corrected company name (C10, C12).
    /// </summary>
    public string CompanyName { get; init; }

    /// <summary>
    /// Gets the corrected company identification (C11, C12).
    /// </summary>
    public string CompanyIdentification { get; init; }

    /// <summary>
    /// Gets a value indicating whether the correction changes the receiver's bank account: its routing number, its
    /// account number or its kind.
    /// </summary>
    public bool ChangesAccount
        => RoutingNumber is not null || AccountNumber is not null || AccountType is not null;

    /// <summary>
    /// Returns a text without the corrected values: a log or an error message must never show a bank account number.
    /// </summary>
    /// <returns>The text.</returns>
    public override string ToString()
        => $"{nameof(AchChangeCorrection)} {{ {nameof(ChangesAccount)} = {ChangesAccount} }}";
}
