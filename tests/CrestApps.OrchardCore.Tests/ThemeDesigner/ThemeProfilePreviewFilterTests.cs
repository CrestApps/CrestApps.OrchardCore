using CrestApps.OrchardCore.SiteResources.Models;
using CrestApps.OrchardCore.ThemeDesigner.Filters;
using CrestApps.OrchardCore.ThemeDesigner.Models;
using CrestApps.OrchardCore.ThemeDesigner.Services;

namespace CrestApps.OrchardCore.Tests.ThemeDesigner;

public sealed class ThemeProfilePreviewFilterTests
{
    [Fact]
    public void ChangesTheAdmin_AProfileOfFrontEndItemsOnly_IsNotAnnouncedOnAdminPages()
    {
        // Arrange
        var content = new ThemeProfileContent([new ThemeProfileItem { Kind = ThemeProfileItemKinds.SiteTemplate, Name = "Layout" }, new ThemeProfileItem { Kind = ThemeProfileItemKinds.Stylesheet, Name = "brand", Resource = new SiteResource { Name = "brand", Target = SiteResourceTarget.Frontend } }]);

        // Act & Assert
        Assert.False(ThemeProfilePreviewFilter.ChangesTheAdmin(content));
    }

    [Fact]
    public void ChangesTheAdmin_AnAdminTemplateOrAResourceTheAdminLoads_IsAnnounced()
    {
        // Arrange
        var withAdminTemplate = new ThemeProfileContent([new ThemeProfileItem { Kind = ThemeProfileItemKinds.AdminTemplate, Name = "Layout" }]);
        var withEverywhereResource = new ThemeProfileContent([new ThemeProfileItem { Kind = ThemeProfileItemKinds.Stylesheet, Name = "brand", Resource = new SiteResource { Name = "brand", Target = SiteResourceTarget.Everywhere } }]);

        // Act & Assert
        Assert.True(ThemeProfilePreviewFilter.ChangesTheAdmin(withAdminTemplate));
        Assert.True(ThemeProfilePreviewFilter.ChangesTheAdmin(withEverywhereResource));
    }
}
