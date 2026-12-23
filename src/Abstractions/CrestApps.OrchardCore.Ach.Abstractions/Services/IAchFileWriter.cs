using CrestApps.OrchardCore.Ach.Models;

namespace CrestApps.OrchardCore.Ach.Services;

/// <summary>
/// Writes Nacha files.
/// </summary>
public interface IAchFileWriter
{
    /// <summary>
    /// Writes a file: the file header, each batch with its entries, addenda, offset entry and control, the file
    /// control, and lines of nines that fill the last block of ten records.
    /// </summary>
    /// <param name="request">What the file holds.</param>
    /// <returns>The file, its records and the trace number of each entry.</returns>
    /// <exception cref="ArgumentException">A routing number that is not nine digits, an account number of an entry or a
    /// written offset entry that is blank or too long, a missing company entry description, a Standard Entry Class this
    /// library doesn't write, a service class code that does not allow the batch's entries, a same-day batch that breaks
    /// the same-day rules, a batch without entries, a key or a trace number two entries share, or fewer trace sequences
    /// than entries.</exception>
    AchFileResult Write(AchFileRequest request);

    /// <summary>
    /// Writes the records of a file as they are, without computing anything: each field is padded or cut to its width.
    /// </summary>
    /// <param name="file">The records.</param>
    /// <returns>The file's text: 94-character records, each followed by <see cref="AchFormat.LineBreak"/>, filled to a
    /// block of ten.</returns>
    string Format(AchFile file);
}
