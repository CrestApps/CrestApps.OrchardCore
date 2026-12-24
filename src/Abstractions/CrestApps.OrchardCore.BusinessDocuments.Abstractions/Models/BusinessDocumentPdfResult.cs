namespace CrestApps.OrchardCore.BusinessDocuments.Models;

/// <summary>
/// A document written as a PDF exactly as it is, or why it was not.
/// </summary>
public sealed class BusinessDocumentPdfResult
{
    /// <summary>
    /// Gets the PDF file, or <see langword="null"/> when there is a <see cref="Problem"/>.
    /// </summary>
    public byte[] Content { get; init; }

    /// <summary>
    /// Gets why there is no file.
    /// </summary>
    public BusinessDocumentPdfProblem Problem { get; init; }

    /// <summary>
    /// Gets the first characters that can't be written, each once, to show to whoever installs a font.
    /// </summary>
    public IReadOnlyList<string> MissingCharacters { get; init; } = [];
}
