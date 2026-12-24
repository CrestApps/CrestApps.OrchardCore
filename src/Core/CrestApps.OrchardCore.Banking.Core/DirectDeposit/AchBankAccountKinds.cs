using CrestApps.OrchardCore.Ach;
using CrestApps.OrchardCore.Banking.Models;

namespace CrestApps.OrchardCore.Banking.DirectDeposit;

/// <summary>
/// Maps the kind of a bank account to the kind of account an ACH entry goes to, and back.
/// </summary>
public static class AchBankAccountKinds
{
    /// <summary>
    /// Returns the ACH account type of a bank account: savings for a savings account, checking otherwise.
    /// </summary>
    /// <param name="kind">The kind of the bank account.</param>
    /// <returns>The ACH account type.</returns>
    public static AchAccountType ToAchAccountType(BankAccountKind kind)
        => kind == BankAccountKind.Savings ? AchAccountType.Savings : AchAccountType.Checking;

    /// <summary>
    /// Returns the kind of bank account of an ACH account type.
    /// </summary>
    /// <param name="accountType">The ACH account type, or <see langword="null"/>.</param>
    /// <returns>The kind, or <see langword="null"/>.</returns>
    public static BankAccountKind? FromAchAccountType(AchAccountType? accountType)
        => accountType switch
        {
            AchAccountType.Checking => BankAccountKind.Checking,
            AchAccountType.Savings => BankAccountKind.Savings,
            _ => null,
        };
}
