namespace CrestApps.OrchardCore.Banking.AchOrigination.Models;

/// <summary>
/// What happened to a bank file.
/// </summary>
public enum AchFileChangeKind
{
    /// <summary>
    /// The file was made.
    /// </summary>
    Created,

    /// <summary>
    /// The file, with its full account numbers, was downloaded.
    /// </summary>
    Downloaded,

    /// <summary>
    /// The file was sent to the bank.
    /// </summary>
    Transmitted,

    /// <summary>
    /// The bank said it took the file.
    /// </summary>
    Acknowledged,

    /// <summary>
    /// The file was refused by the bank or never sent.
    /// </summary>
    Rejected,

    /// <summary>
    /// A send that stopped half way did not reach the bank, so the file waits to be sent again.
    /// </summary>
    Reopened,

    /// <summary>
    /// A person said that a downloaded file was not uploaded, so the site may send it.
    /// </summary>
    NotUploaded,
}
