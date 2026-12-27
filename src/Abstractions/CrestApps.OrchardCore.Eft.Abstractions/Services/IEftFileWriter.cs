using CrestApps.OrchardCore.Eft.Models;

namespace CrestApps.OrchardCore.Eft.Services;

/// <summary>
/// Writes the EFT file of Payments Canada Standard 005.
/// </summary>
public interface IEftFileWriter
{
    /// <summary>
    /// Writes a file, or says everything that keeps it from being written.
    /// </summary>
    /// <param name="request">What the file holds.</param>
    /// <returns>The file, or the errors.</returns>
    EftFileResult Write(EftFileRequest request);
}
