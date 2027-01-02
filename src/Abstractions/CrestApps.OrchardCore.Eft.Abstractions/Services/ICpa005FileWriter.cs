using CrestApps.OrchardCore.Eft.Models;
using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.Eft.Services;

/// <summary>
/// Writes the EFT file of Payments Canada Standard 005.
/// </summary>
public interface ICpa005FileWriter
{
    /// <summary>
    /// Says everything that keeps a file from being written. An account number left empty is not checked, so a file can be
    /// checked before the numbers are read.
    /// </summary>
    /// <param name="request">What the file holds.</param>
    /// <returns>The errors; empty when the file can be written.</returns>
    IReadOnlyList<LocalizedString> Validate(Cpa005FileRequest request);

    /// <summary>
    /// Writes a file, or says everything that keeps it from being written.
    /// </summary>
    /// <param name="request">What the file holds.</param>
    /// <returns>The file, or the errors.</returns>
    Cpa005FileResult Write(Cpa005FileRequest request);
}
