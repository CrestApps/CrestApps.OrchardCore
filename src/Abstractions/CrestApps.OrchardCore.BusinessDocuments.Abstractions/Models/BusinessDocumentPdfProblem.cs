namespace CrestApps.OrchardCore.BusinessDocuments.Models;

/// <summary>
/// Why a document could not be written as a PDF exactly as it is.
/// </summary>
public enum BusinessDocumentPdfProblem
{
    /// <summary>
    /// It could.
    /// </summary>
    None,

    /// <summary>
    /// No font installed on the server has all of its characters. Installing one solves it.
    /// </summary>
    MissingCharacters,

    /// <summary>
    /// It has text the PDF writer can't write with any font: text that runs from right to left, text whose letters must be
    /// joined, stacked or reordered, or a character such as an emoji.
    /// </summary>
    UnsupportedText,
}
