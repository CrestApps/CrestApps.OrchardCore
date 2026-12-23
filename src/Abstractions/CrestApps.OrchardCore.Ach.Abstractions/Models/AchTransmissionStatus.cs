namespace CrestApps.OrchardCore.Ach.Models;

/// <summary>
/// Where a file stands after a transport handled it.
/// </summary>
public enum AchTransmissionStatus
{
    /// <summary>
    /// The transport could not send the file.
    /// </summary>
    Failed,

    /// <summary>
    /// The file waits for a person to download it and upload it to the bank.
    /// </summary>
    AwaitingManualUpload,

    /// <summary>
    /// The transport delivered the file to the bank.
    /// </summary>
    Transmitted,
}
