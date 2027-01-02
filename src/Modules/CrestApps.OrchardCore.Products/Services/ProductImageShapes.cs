using CrestApps.OrchardCore.Products.Core.Listing;

namespace CrestApps.OrchardCore.Products.Services;

/// <summary>
/// The sizes that belong to the shapes of product images.
/// </summary>
internal static class ProductImageShapes
{
    /// <summary>
    /// Gets the value of the CSS property 'aspect-ratio', or <see langword="null"/> when the cards have no images.
    /// </summary>
    /// <param name="ratio">The shape.</param>
    public static string GetAspectRatio(ProductImageAspectRatio ratio)
        => ratio switch
        {
            ProductImageAspectRatio.Square => "1 / 1",
            ProductImageAspectRatio.Portrait => "3 / 4",
            ProductImageAspectRatio.Wide => "16 / 9",
            ProductImageAspectRatio.None => null,
            _ => "4 / 3",
        };

    /// <summary>
    /// Gets the size the image of a card is scaled to.
    /// </summary>
    /// <param name="ratio">The shape.</param>
    public static (int Width, int Height) GetCardSize(ProductImageAspectRatio ratio)
        => ratio switch
        {
            ProductImageAspectRatio.Square => (640, 640),
            ProductImageAspectRatio.Portrait => (480, 640),
            ProductImageAspectRatio.Wide => (640, 360),
            _ => (640, 480),
        };
}
