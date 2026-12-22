namespace CrestApps.OrchardCore.Banking.AchOrigination.Models;

/// <summary>
/// Where a bank file stands.
/// </summary>
public enum AchFileStatus
{
    /// <summary>
    /// The file is made and waits to be sent to the bank.
    /// </summary>
    Created,

    /// <summary>
    /// The file was being handed to its transport when something stopped: check with the bank whether it arrived.
    /// </summary>
    Transmitting,

    /// <summary>
    /// The file was sent to the bank.
    /// </summary>
    Transmitted,

    /// <summary>
    /// The bank said it took the file.
    /// </summary>
    Acknowledged,

    /// <summary>
    /// The file was refused by the bank or never sent: none of its entries moved money.
    /// </summary>
    Rejected,
}
