using CrestApps.OrchardCore.Addresses.Models;
using CrestApps.OrchardCore.Assets.Drivers;
using CrestApps.OrchardCore.Assets.ViewModels;

namespace CrestApps.OrchardCore.Tests.Assets;

/// <summary>
/// The asset editor's place comes from the Addresses editor and keeps its map position while the place has not moved; its
/// documents come from the media picker when the media library is on.
/// </summary>
public sealed class AssetEditorLocationTests
{
    [Fact]
    public void KeepCoordinates_KeepsThePosition_OfAPlaceThatHasNotMoved()
    {
        // Arrange
        var existing = new Address { AddressLine1 = "1 Main St", City = "Springfield", PostalCode = "62701", Country = "US", Latitude = 1, Longitude = 2, GeocodeSource = "test" };

        // Act
        var same = AssetDisplayDriver.KeepCoordinates(new Address { AddressLine1 = "1 MAIN ST", City = "Springfield", PostalCode = "62701", Country = "US", Region = "IL" }, existing);
        var moved = AssetDisplayDriver.KeepCoordinates(new Address { AddressLine1 = "2 Main St", City = "Springfield", PostalCode = "62701", Country = "US" }, existing);

        // Assert
        Assert.Equal(1, same.Latitude);
        Assert.Equal(2, same.Longitude);
        Assert.Equal("IL", same.Region);
        Assert.Null(moved.Latitude);
        Assert.Null(moved.GeocodeSource);
        Assert.Null(AssetDisplayDriver.KeepCoordinates(null, existing));
    }

    [Fact]
    public void DocumentsOf_ReadsTheMediaPickersItems_LeavingOutRemovedOnes()
    {
        // Arrange
        var model = new AssetEditViewModel
        {
            DocumentPaths = """[{"path":"manuals/van.pdf"},{"path":"old.pdf","isRemoved":true},{"path":" certificates/mot.pdf "},{"path":"manuals/van.pdf"}]""",
            Documents = "ignored.pdf",
        };

        // Act and assert
        Assert.Equal(["manuals/van.pdf", "certificates/mot.pdf"], AssetDisplayDriver.DocumentsOf(model));
        Assert.Empty(AssetDisplayDriver.DocumentsOf(new AssetEditViewModel { DocumentPaths = "" }));
    }

    [Fact]
    public void DocumentsOf_ReadsTheLinesOfTheTextBox_WithoutTheMediaLibrary()
        => Assert.Equal(["a.pdf", "b.pdf"], AssetDisplayDriver.DocumentsOf(new AssetEditViewModel { Documents = "a.pdf\r\n\r\n b.pdf " }));
}
