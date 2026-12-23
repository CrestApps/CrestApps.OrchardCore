using System.Text;
using System.Text.Encodings.Web;
using CrestApps.OrchardCore.BusinessDocuments.Models;
using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.Proposals.Services;

/// <summary>
/// Writes the document the client signs: everything the estimate prints, the terms of the agreement in words, and the
/// fingerprint of the values it becomes.
/// </summary>
internal sealed class ProposalDocumentWriter
{
    internal readonly IStringLocalizer S;

    public ProposalDocumentWriter(IStringLocalizer<ProposalDocumentWriter> stringLocalizer)
    {
        S = stringLocalizer;
    }

    public string Write(BusinessDocument document, IEnumerable<string> summary, string fingerprint)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(summary);
        ArgumentException.ThrowIfNullOrEmpty(fingerprint);

        var html = new StringBuilder();
        var columns = (document.Columns ?? []).Where(column => column is not null).ToArray();

        html.Append("<h2>").Append(Encode(S["Proposal {0}", document.Number])).Append("</h2>");
        WriteParty(html, S["From"], document.Issuer);
        WriteParty(html, document.RecipientTitle, document.Recipient);
        WriteParty(html, document.ShipToTitle, document.ShipTo);

        if (document.Fields is { Count: > 0 } fields)
        {
            html.Append("<p>").Append(string.Join("<br>", fields.Where(field => field is not null).Select(field => $"<strong>{Encode(field.Label)}:</strong> {Encode(field.Value)}"))).Append("</p>");
        }

        // A table of five columns doesn't fit a phone, so it scrolls in its own box and never the page.
        html.Append("<div class=\"table-responsive\"><table class=\"table\"><thead><tr>");

        foreach (var column in columns)
        {
            html.Append("<th").Append(AlignmentOf(column)).Append('>').Append(Encode(column.Title)).Append("</th>");
        }

        html.Append("</tr></thead><tbody>");

        foreach (var row in (document.Rows ?? []).Where(row => row is not null))
        {
            WriteRow(html, row, columns);
        }

        html.Append("</tbody></table></div><table class=\"table\"><tbody>");

        foreach (var total in (document.Totals ?? []).Where(total => total is not null))
        {
            var (open, close) = total.Emphasized ? ("<strong>", "</strong>") : (string.Empty, string.Empty);

            html.Append("<tr><td>").Append(open).Append(Encode(total.Label)).Append(close)
                .Append("</td><td class=\"text-end\">").Append(open).Append(Encode(total.Value)).Append(close).Append("</td></tr>");
        }

        html.Append("</tbody></table>");

        if (summary.ToArray() is { Length: > 0 } lines)
        {
            html.Append("<h3>").Append(Encode(S["What you agree to"])).Append("</h3><ul>");

            foreach (var line in lines)
            {
                html.Append("<li>").Append(Encode(line)).Append("</li>");
            }

            html.Append("</ul>");
        }

        foreach (var section in (document.Sections ?? []).Where(section => !string.IsNullOrWhiteSpace(section?.Text)))
        {
            html.Append("<h3>").Append(Encode(section.Title)).Append("</h3><p>").Append(EncodeLines(section.Text)).Append("</p>");
        }

        if (!string.IsNullOrWhiteSpace(document.Footer))
        {
            html.Append("<p>").Append(EncodeLines(document.Footer)).Append("</p>");
        }

        // The sanitizer keeps it, and it is how the signature is tied to the values the agreement is made from.
        html.Append("<p><small>").Append(Encode(S["Document code: {0}", fingerprint])).Append("</small></p>");

        return html.ToString();
    }

    private static void WriteParty(StringBuilder html, string title, BusinessDocumentParty party)
    {
        if (party is null)
        {
            return;
        }

        var lines = new[] { party.Name }
            .Concat(party.Lines ?? [])
            .Concat([party.TaxId, party.Email, party.Phone, party.Website])
            .Where(line => !string.IsNullOrWhiteSpace(line))
            .Select(Encode)
            .ToArray();

        if (lines.Length > 0)
        {
            html.Append("<p><strong>").Append(Encode(title)).Append("</strong><br>").Append(string.Join("<br>", lines)).Append("</p>");
        }
    }

    private static void WriteRow(StringBuilder html, BusinessDocumentRow row, BusinessDocumentColumn[] columns)
    {
        if (row.Kind is BusinessDocumentRowKind.Section or BusinessDocumentRowKind.Note)
        {
            var text = string.Join(" ", (row.Cells ?? new Dictionary<string, string>()).Values.Where(cell => !string.IsNullOrWhiteSpace(cell)));

            html.Append("<tr><td colspan=\"").Append(columns.Length).Append("\">")
                .Append(row.Kind == BusinessDocumentRowKind.Section ? $"<strong>{Encode(text)}</strong>" : Encode(text));
            WriteDetail(html, row);
            html.Append("</td></tr>");

            return;
        }

        html.Append("<tr>");

        for (var i = 0; i < columns.Length; i++)
        {
            var column = columns[i];

            html.Append("<td").Append(AlignmentOf(column)).Append('>');

            if (row.Cells is not null && column.Name is not null && row.Cells.TryGetValue(column.Name, out var cell))
            {
                html.Append(Encode(cell));
            }

            if (i == 0)
            {
                WriteDetail(html, row);
            }

            html.Append("</td>");
        }

        html.Append("</tr>");
    }

    private static void WriteDetail(StringBuilder html, BusinessDocumentRow row)
    {
        if (!string.IsNullOrWhiteSpace(row.Detail))
        {
            html.Append("<br><small>").Append(EncodeLines(row.Detail)).Append("</small>");
        }
    }

    private static string AlignmentOf(BusinessDocumentColumn column)
        => column.Alignment == BusinessDocumentAlignment.End ? " class=\"text-end\"" : string.Empty;

    private static string Encode(string text)
        => HtmlEncoder.Default.Encode(text ?? string.Empty);

    private static string EncodeLines(string text)
        => string.Join("<br>", text.Trim().Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n').Select(Encode));
}
