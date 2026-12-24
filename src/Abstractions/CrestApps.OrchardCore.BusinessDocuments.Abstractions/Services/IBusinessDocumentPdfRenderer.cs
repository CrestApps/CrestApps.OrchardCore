using CrestApps.OrchardCore.BusinessDocuments.Models;

namespace CrestApps.OrchardCore.BusinessDocuments.Services;

/// <summary>
/// Renders a <see cref="BusinessDocument"/> as a PDF file. It is registered only when the Business Documents PDF
/// feature is enabled, so a consumer that offers a PDF asks for it as an optional service.
/// </summary>
public interface IBusinessDocumentPdfRenderer
{
    /// <summary>
    /// Renders the document. A character the font has no glyph for is written as a question mark, and an accent may be left
    /// out; use <see cref="RenderExactAsync"/> for a document that must not lose any of its text.
    /// </summary>
    /// <param name="document">The document to render.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>The PDF file.</returns>
    Task<byte[]> RenderAsync(BusinessDocument document, CancellationToken cancellationToken = default);

    /// <summary>
    /// Renders the document only when every character of it can be written as it is, for a file that is kept as a proof,
    /// such as the copy of a signed document. When the usual font lacks a character, another installed font that has all of
    /// the document's characters writes it.
    /// </summary>
    /// <param name="document">The document to render.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>The PDF file, or why the document can't be written.</returns>
    Task<BusinessDocumentPdfResult> RenderExactAsync(BusinessDocument document, CancellationToken cancellationToken = default);

    /// <summary>
    /// Gets whether the usual font writes a text as it is, so a caller can choose another mark, such as a hyphen for a
    /// bullet, where the font lacks one.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <returns><see langword="true"/> when nothing of the text is lost.</returns>
    bool CanWrite(string text);
}
