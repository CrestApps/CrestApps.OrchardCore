using CrestApps.OrchardCore.Pdf.Models;
using CrestApps.OrchardCore.Recipes.Core.Schemas.Parts;
using CrestApps.OrchardCore.Skills.IssuedCertificates.Models;
using Json.Schema;
using static CrestApps.OrchardCore.Recipes.Core.Schemas.RecordSchemaBuilders;

namespace CrestApps.OrchardCore.Skills.Recipes;

/// <summary>
/// Describes <see cref="CertificateTemplatePart"/> to CrestApps Recipes.
/// </summary>
internal sealed class CertificateTemplatePartSchemaDefinition : PartSchemaDefinitionBase
{
    /// <inheritdoc/>
    public override string Name => nameof(CertificateTemplatePart);

    /// <inheritdoc/>
    protected override JsonSchemaBuilder BuildSettingsCore()
        => new JsonSchemaBuilder()
            .Type(SchemaValueType.Object)
            .AdditionalProperties(true);

    /// <inheritdoc/>
    protected override JsonSchemaBuilder BuildPartSchemaCore()
        => Record(
            "How issued certificates are printed: page, colors, font, the Liquid text blocks and the QR code that leads to the verification page. The background image is the part's BackgroundImage media field.",
            (nameof(CertificateTemplatePart.PageSize), Text("The paper: Letter or A4.")),
            (nameof(CertificateTemplatePart.Landscape), Flag("Whether the page lies on its side.")),
            (nameof(CertificateTemplatePart.FontFamily), Text("The installed font family the certificate is written in; empty uses the default sans-serif font.")),
            (nameof(CertificateTemplatePart.AccentColor), Text("The accent color, such as #1E3A8A.")),
            (nameof(CertificateTemplatePart.TextColor), Text("The text color.")),
            (nameof(CertificateTemplatePart.ShowBorder), Flag("Whether a double border in the accent color frames the page.")),
            (nameof(CertificateTemplatePart.ShowQrCode), Flag("Whether the QR code of the verification page is printed.")),
            (nameof(CertificateTemplatePart.QrX), DecimalNumber("The left of the QR code, in points.")),
            (nameof(CertificateTemplatePart.QrTop), DecimalNumber("The top of the QR code, in points.")),
            (nameof(CertificateTemplatePart.QrSize), DecimalNumber("The size of the QR code, in points.")),
            (nameof(CertificateTemplatePart.Blocks), ListOf(Record(
                "A block of text on a certificate template, written in Liquid.",
                (nameof(CertificateTemplateBlock.Text), Text("The Liquid text, such as {{ Certificate.HolderName }}.")),
                (nameof(CertificateTemplateBlock.X), DecimalNumber("The left of the block, in points from the left of the page.")),
                (nameof(CertificateTemplateBlock.Top), DecimalNumber("The top of the block, in points from the top of the page.")),
                (nameof(CertificateTemplateBlock.Width), DecimalNumber("The width the text wraps to; 0 spans the page between margins of X on both sides.")),
                (nameof(CertificateTemplateBlock.FontSize), DecimalNumber("The font size, in points.")),
                (nameof(CertificateTemplateBlock.Bold), Flag("Whether the text is bold.")),
                (nameof(CertificateTemplateBlock.Alignment), Choice<PdfTextAlignment>("How the lines sit across the width.")),
                (nameof(CertificateTemplateBlock.Accent), Flag("Whether the block takes the accent color instead of the text color.")),
                (nameof(CertificateTemplateBlock.MaxLines), WholeNumber("The most lines written; 0 writes every line."))), "The text blocks.")));
}
