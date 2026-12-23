using CrestApps.OrchardCore.BusinessDocuments.Models;

namespace CrestApps.OrchardCore.Signatures.Core.Services;

/// <summary>
/// The parts of a certificate that other modules add. They are no part of what was signed, so one whose characters the
/// PDF can't show is left out, and never keeps the signed copy from being made.
/// </summary>
internal sealed class CertificateExtras
{
    private readonly HashSet<object> _own;
    private readonly BusinessDocument _document;
    private readonly string _footer;

    /// <summary>
    /// Initializes a new instance of the <see cref="CertificateExtras"/> class.
    /// </summary>
    /// <param name="document">The certificate, before other modules add to it.</param>
    public CertificateExtras(BusinessDocument document)
    {
        _document = document;
        _footer = document.Footer;
        _own = new HashSet<object>([.. document.Sections, .. document.Fields], ReferenceEqualityComparer.Instance);
    }

    /// <summary>
    /// Leaves out what was added since and can't be shown. A section keeps its title when that can be.
    /// </summary>
    /// <param name="canShow">Whether the PDF can show a text.</param>
    /// <param name="replacement">What a section says in place of its text.</param>
    /// <returns><see langword="true"/> when something was left out.</returns>
    public bool LeaveOut(Func<string, bool> canShow, string replacement)
    {
        var leftOut = false;

        foreach (var section in _document.Sections.Where(section => section is not null && !_own.Contains(section)).ToArray())
        {
            if (Shows(canShow, section.Title, section.Text, section.ImageDescription))
            {
                continue;
            }

            leftOut = true;

            if (string.IsNullOrEmpty(section.Title) || !canShow(section.Title))
            {
                _document.Sections.Remove(section);

                continue;
            }

            var index = _document.Sections.IndexOf(section);
            _document.Sections[index] = new BusinessDocumentSection(section.Title, replacement);
        }

        foreach (var field in _document.Fields.Where(field => field is not null && !_own.Contains(field) && !Shows(canShow, field.Label, field.Value)).ToArray())
        {
            _document.Fields.Remove(field);
            leftOut = true;
        }

        // A table with a row missing would mislead, so it goes whole.
        if (!Shows(canShow, [
            .. _document.Columns.Select(column => column?.Title),
            .. _document.Rows.SelectMany(row => row is null ? [] : row.Cells.Values.Append(row.Detail)),
            .. _document.Totals.SelectMany(total => total is null ? [] : new[] { total.Label, total.Value })]))
        {
            _document.Columns.Clear();
            _document.Rows.Clear();
            _document.Totals.Clear();
            leftOut = true;
        }

        if (!Shows(canShow, _document.Watermark))
        {
            _document.Watermark = null;
            leftOut = true;
        }

        if (!Shows(canShow, _document.ShipToTitle) || !Shows(canShow, _document.ShipTo))
        {
            _document.ShipToTitle = null;
            _document.ShipTo = null;
            leftOut = true;
        }

        if (!string.Equals(_document.Footer, _footer, StringComparison.Ordinal) && !Shows(canShow, _document.Footer))
        {
            _document.Footer = _footer;
            leftOut = true;
        }

        if (!Shows(canShow, _document.Issuer))
        {
            _document.Issuer = null;
            leftOut = true;
        }

        return leftOut;
    }

    private static bool Shows(Func<string, bool> canShow, BusinessDocumentParty party)
        => party is null || Shows(canShow, [party.Name, party.TaxId, party.Email, party.Phone, party.Website, .. party.Lines ?? []]);

    private static bool Shows(Func<string, bool> canShow, params string[] texts)
        => texts.All(text => string.IsNullOrWhiteSpace(text) || canShow(text));
}
