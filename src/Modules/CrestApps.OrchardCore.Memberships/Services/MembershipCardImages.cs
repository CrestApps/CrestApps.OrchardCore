using QRCoder;

namespace CrestApps.OrchardCore.Memberships.Services;

/// <summary>
/// Draws a member card number as a QR code, for a front-desk scanner to read from a phone or a printed card.
/// </summary>
internal static class MembershipCardImages
{
    /// <summary>
    /// Returns an SVG QR code of a card number, sized to its container.
    /// </summary>
    /// <param name="cardNumber">The card number.</param>
    public static string ToSvg(string cardNumber)
    {
        if (string.IsNullOrEmpty(cardNumber))
        {
            return null;
        }

        using var generator = new QRCodeGenerator();
        using var data = generator.CreateQrCode(cardNumber, QRCodeGenerator.ECCLevel.M);

        // A view box rather than a fixed size, so the page sizes it; dark on white, as scanners expect.
        return new SvgQRCode(data).GetGraphic(8, "#000000", "#ffffff", drawQuietZones: true, sizingMode: SvgQRCode.SizingMode.ViewBoxAttribute);
    }
}
