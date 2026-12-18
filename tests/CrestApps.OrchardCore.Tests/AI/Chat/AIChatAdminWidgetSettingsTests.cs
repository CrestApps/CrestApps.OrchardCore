using System.Text.Json;
using System.Text.Json.Nodes;
using CrestApps.OrchardCore.AI.Chat.Settings;

namespace CrestApps.OrchardCore.Tests.AI.Chat;

public sealed class AIChatAdminWidgetSettingsTests
{
    [Fact]
    public void DisplayMode_IsStoredByName()
    {
        var settings = new AIChatAdminWidgetSettings
        {
            ProfileId = "profile",
            DisplayMode = AIChatAdminWidgetDisplayMode.Offcanvas,
        };

        var node = JsonSerializer.SerializeToNode(settings, JOptions.Default);

        Assert.Equal("Offcanvas", node![nameof(AIChatAdminWidgetSettings.DisplayMode)]!.GetValue<string>());
    }

    [Fact]
    public void DisplayMode_ReadsTheStoredName()
    {
        var settings = JsonSerializer.Deserialize<AIChatAdminWidgetSettings>(
            """{"ProfileId":"profile","DisplayMode":"Offcanvas"}""",
            JOptions.Default);

        Assert.Equal(AIChatAdminWidgetDisplayMode.Offcanvas, settings!.DisplayMode);
    }

    [Fact]
    public void NewSettings_HaveTheirDefault_WhenSettingsSavedBeforeTheyExisted()
    {
        var stored = new JsonObject
        {
            ["ProfileId"] = "profile",
            ["MaxSessions"] = 10,
            ["PrimaryColor"] = "#41b670",
            ["SendPageContext"] = true,
        };

        var settings = stored.Deserialize<AIChatAdminWidgetSettings>(JOptions.Default);

        Assert.Equal(AIChatAdminWidgetDisplayMode.Floating, settings!.DisplayMode);
        Assert.Equal(AIChatAdminWidgetSettings.DefaultMessageCount, settings.MessageCount);
    }
}
