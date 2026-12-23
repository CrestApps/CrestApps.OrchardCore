using CrestApps.OrchardCore.Banking.AchOrigination.Models;

namespace CrestApps.OrchardCore.Banking.AchOrigination.Core.Services;

/// <summary>
/// Records on a file that the bank sent back something about it, which proves that the bank processed it.
/// </summary>
internal static class AchFileAnswer
{
    /// <summary>
    /// Records the answer. A file that was not recorded as sent is sent from then on; a rejected one stays rejected.
    /// </summary>
    /// <param name="file">The file.</param>
    /// <param name="nowUtc">The time.</param>
    /// <returns>Whether the file became sent.</returns>
    public static bool Record(AchOriginatedFile file, DateTime nowUtc)
    {
        file.ProcessedUtc ??= nowUtc;

        if (file.Status is not (AchFileStatus.Created or AchFileStatus.Transmitting))
        {
            return false;
        }

        // The claim stays: what is sending the file is right, and says so when it is done. Who sent a file nothing on the
        // site sent is not known.
        file.Status = AchFileStatus.Transmitted;
        file.TransmittedUtc = file.TransmissionStartedUtc ?? nowUtc;

        return true;
    }
}
