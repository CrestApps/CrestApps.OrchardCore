using Moq;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.Tests.Subscriptions.Fakes;

/// <summary>
/// Creates the settings of a store that sells sites.
/// </summary>
internal static class TestSiteSettings
{
    public static ISiteService WithBaseUrl(string baseUrl)
    {
        var settings = new Mock<ISite>();
        settings.SetupGet(site => site.BaseUrl).Returns(baseUrl);

        var service = new Mock<ISiteService>();
        service.Setup(site => site.GetSiteSettingsAsync()).ReturnsAsync(settings.Object);

        return service.Object;
    }
}
