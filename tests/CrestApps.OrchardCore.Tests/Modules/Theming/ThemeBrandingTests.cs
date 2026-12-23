using CrestApps.OrchardCore.Theming.Core.Services;
using CrestApps.OrchardCore.Theming.Models;
using CrestApps.OrchardCore.Theming.Services;
using Microsoft.AspNetCore.Http;
using Moq;
using OrchardCore.Entities;
using OrchardCore.Media;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.Tests.Modules.Theming;

public sealed class ThemeBrandingTests
{
    private readonly Mock<IMediaFileStore> _media = new();

    public ThemeBrandingTests()
    {
        _media.Setup(store => store.MapPathToPublicUrl(It.IsAny<string>())).Returns((string path) => "/media/" + path);
        _media.Setup(store => store.CreateFileFromStreamAsync(It.IsAny<string>(), It.IsAny<Stream>(), It.IsAny<bool>()))
            .ReturnsAsync((string path, Stream _, bool _) => path);
    }

    [Fact]
    public void BothTheLogoAndTheName_AreShownByDefault()
    {
        var settings = new ThemeBrandingSettings();

        Assert.True(settings.ShowLogo);
        Assert.True(settings.ShowSiteName);
    }

    [Theory]
    [InlineData(true, true, "logo.png", null, "/media/logo.png", null, true)]
    [InlineData(false, true, "logo.png", null, "/media/logo.png", null, false)]
    [InlineData(true, false, "logo.png", "dark.png", null, null, true)]
    [InlineData(false, false, "logo.png", null, null, null, true)]
    [InlineData(false, true, null, null, null, null, true)]
    [InlineData(false, true, "logo.png", "dark.png", "/media/logo.png", "/media/dark.png", false)]
    [InlineData(false, true, null, "dark.png", "/media/dark.png", null, false)]
    [InlineData(false, true, "logo.png", "logo.png", "/media/logo.png", null, false)]
    public async Task Branding_FollowsTheSettings_AndNeverLeavesTheHeaderEmpty(bool showName, bool showLogo, string path, string darkPath, string expectedUrl, string expectedDarkUrl, bool expectedName)
    {
        var site = new SiteSettings { SiteName = "Contoso" };
        site.Put(new ThemeBrandingSettings { ShowSiteName = showName, ShowLogo = showLogo, LogoPath = path, DarkLogoPath = darkPath });
        var siteService = new Mock<ISiteService>();
        siteService.Setup(service => service.GetSiteSettingsAsync()).ReturnsAsync(site);

        var branding = await new ThemeBrandingService(siteService.Object, _media.Object).GetAsync();

        Assert.Equal(new ThemeBranding("Contoso", expectedUrl, expectedDarkUrl, expectedName), branding);
    }

    [Fact]
    public async Task Logo_IsKeptUnderANewNameWithTheExtensionOfItsBytes()
    {
        var path = await new ThemeLogoStore(_media.Object).SaveAsync(File([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0, 0, 0, 13], "..\\logo.html.png"));

        Assert.Matches("^site-theme/logo-[0-9a-f]{32}\\.png$", path);
    }

    [Theory]
    [InlineData("<svg xmlns='http://www.w3.org/2000/svg'><script>alert(1)</script></svg>", "logo.svg")]
    [InlineData("<html><script>alert(1)</script></html>", "logo.png")]
    public async Task Logo_ThatIsNotAPicture_IsRefused(string content, string fileName)
    {
        Assert.Null(await new ThemeLogoStore(_media.Object).SaveAsync(File(System.Text.Encoding.UTF8.GetBytes(content), fileName)));

        _media.Verify(store => store.CreateFileFromStreamAsync(It.IsAny<string>(), It.IsAny<Stream>(), It.IsAny<bool>()), Times.Never);
    }

    [Theory]
    [InlineData("site-theme/logo-1.png", true)]
    [InlineData("images/logo.png", false)]
    [InlineData(null, false)]
    public async Task Delete_OnlyTakesFilesTheStoreSaved(string path, bool isDeleted)
    {
        await new ThemeLogoStore(_media.Object).DeleteAsync(path);

        _media.Verify(store => store.TryDeleteFileAsync(It.IsAny<string>()), isDeleted ? Times.Once : Times.Never);
    }

    private static FormFile File(byte[] content, string name)
        => new(new MemoryStream(content), 0, content.Length, "logo", name) { Headers = new HeaderDictionary(), ContentType = "image/png" };
}
