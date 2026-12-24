namespace CrestApps.OrchardCore.Banking.AchOrigination.Models;

/// <summary>
/// What the bank sent back about an entry.
/// </summary>
public enum AchReturnItemKind
{
    /// <summary>
    /// The entry came back: the payment did not go through.
    /// </summary>
    Return,

    /// <summary>
    /// The originating bank dishonored a return. It never closes a payment: a person settles it.
    /// </summary>
    DishonoredReturn,

    /// <summary>
    /// The receiving bank contested a dishonored return. It never closes a payment: a person settles it.
    /// </summary>
    ContestedReturn,

    /// <summary>
    /// The payment went through and the account's details must be corrected before the next one.
    /// </summary>
    NoticeOfChange,
}
