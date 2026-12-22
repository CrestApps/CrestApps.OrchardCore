using CrestApps.OrchardCore.BusinessDocuments.Core;
using CrestApps.OrchardCore.BusinessDocuments.Models;
using CrestApps.OrchardCore.Pdf;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging;

namespace CrestApps.OrchardCore.BusinessDocuments.Services;

/// <summary>
/// The default <see cref="IBusinessDocumentPdfRenderer"/>, written with PdfPig on the shared PDF layout primitives. The
/// logo is read only from the site's media library, never from the network.
/// </summary>
internal sealed class BusinessDocumentPdfRenderer : IBusinessDocumentPdfRenderer
{
    private readonly IBusinessDocumentLogoLoader _logoLoader;
    private readonly ILogger _logger;

    internal readonly IStringLocalizer S;

    public BusinessDocumentPdfRenderer(
        IBusinessDocumentLogoLoader logoLoader,
        IStringLocalizer<BusinessDocumentPdfRenderer> stringLocalizer,
        ILogger<BusinessDocumentPdfRenderer> logger)
    {
        _logoLoader = logoLoader;
        S = stringLocalizer;
        _logger = logger;
    }

    /// <summary>
    /// Gets or sets the font files the documents are written in; the installed fonts unless a test sets others.
    /// </summary>
    internal PdfFontSet Fonts { get; set; } = PdfFontSet.GetInstalled(BusinessDocumentPdfTheme.FontFamily);

    /// <summary>
    /// Gets or sets how a font with all of some characters is found; among the installed fonts unless a test sets another.
    /// </summary>
    internal Func<IEnumerable<char>, PdfFontSet> FindFonts { get; set; } = PdfFontSet.FindInstalled;

    public Task<byte[]> RenderAsync(BusinessDocument document, CancellationToken cancellationToken = default)
        => WriteAsync(document, Fonts, coverage: null, cancellationToken);

    public async Task<BusinessDocumentPdfResult> RenderExactAsync(BusinessDocument document, CancellationToken cancellationToken = default)
    {
        var coverage = new PdfTextCoverage();
        var content = await WriteAsync(document, Fonts, coverage, cancellationToken);

        // The characters are known once the document is laid out, labels and page numbers included.
        if (!coverage.IsComplete && !coverage.HasUnsupportedText && FindFonts(coverage.Characters) is { } fonts)
        {
            coverage = new PdfTextCoverage();
            content = await WriteAsync(document, fonts, coverage, cancellationToken);
        }

        if (coverage.IsComplete)
        {
            return new BusinessDocumentPdfResult { Content = content };
        }

        return new BusinessDocumentPdfResult
        {
            Problem = coverage.HasUnsupportedText ? BusinessDocumentPdfProblem.UnsupportedText : BusinessDocumentPdfProblem.MissingCharacters,
            MissingCharacters = coverage.Missing,
        };
    }

    public bool CanWrite(string text)
    {
        using var writer = new PdfDocumentWriter();

        return writer.AddRegularFont(Fonts).CanWrite(text) && writer.AddBoldFont(Fonts).CanWrite(text);
    }

    private async Task<byte[]> WriteAsync(BusinessDocument document, PdfFontSet fonts, PdfTextCoverage coverage, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(document);

        var logo = string.IsNullOrWhiteSpace(document.LogoUrl)
            ? null
            : await _logoLoader.LoadAsync(document.LogoUrl, cancellationToken);

        // Without a TrueType font the PDF falls back to Helvetica, which writes only the characters of ASCII.
        if (fonts.Regular is null)
        {
            BusinessDocumentPdfTelemetry.RecordFontFallback(_logger);
        }

        using var culture = BusinessDocumentCulture.Use(document.Culture);

        var labels = new BusinessDocumentPdfLabels(
            S["Bill to"].Value,
            S["Ship to"].Value,
            S["Tax ID: {0}"].Value,
            S["Page {0} of {1}"].Value);

        try
        {
            return new BusinessDocumentPdfWriter(document, labels, fonts, logo) { Coverage = coverage }.Build();
        }
        catch (Exception exception) when ((logo is not null || document.Sections?.Any(section => section?.Image is not null) == true) && exception is not OperationCanceledException)
        {
            // An image PdfPig cannot embed, such as an unusual PNG, never stops the document: it is written without it.
            BusinessDocumentPdfTelemetry.ImageNotDrawn(_logger, exception);

            return new BusinessDocumentPdfWriter(document, labels, fonts, logo: null, drawSectionImages: false) { Coverage = coverage }.Build();
        }
    }
}
