using CrestApps.OrchardCore.Ach.Models;

namespace CrestApps.OrchardCore.Ach.Services;

/// <summary>
/// Reads Nacha files: whole files back into their records, and a bank's return files into returns and notifications of
/// change.
/// </summary>
public interface IAchFileReader
{
    /// <summary>
    /// Reads a file into its records and checks its controls against its entries.
    /// </summary>
    /// <param name="text">The file, with or without line breaks between records.</param>
    /// <returns>The records and what is wrong with the file.</returns>
    AchFileReadResult Read(string text);

    /// <summary>
    /// Reads a bank's return file: each return addenda (type 99) gives a return, each notification of change addenda
    /// (type 98) a notification. The batch and file controls are checked against the records they count.
    /// </summary>
    /// <param name="text">The file.</param>
    /// <returns>The returns and notifications that were read, and what is wrong with the file: an addenda too short to
    /// read, a missing batch or file control, and controls that count other batches or records than the file holds. With
    /// any of these, returns may be missing.</returns>
    AchReturnFileReadResult ReadReturns(string text);

    /// <summary>
    /// Reads the corrected data of a notification of change by its change code.
    /// </summary>
    /// <param name="changeCode">The change code, such as C01.</param>
    /// <param name="correctedData">The corrected data, as the addenda holds it (29 characters, trailing spaces may be
    /// trimmed).</param>
    /// <returns>The correction, or <see langword="null"/> for a code that is not a Nacha change code.</returns>
    AchChangeCorrection ReadCorrection(string changeCode, string correctedData);
}
