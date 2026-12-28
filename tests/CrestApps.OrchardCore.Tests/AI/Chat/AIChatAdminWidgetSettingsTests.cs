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
    public void IsEnabled_IsNotStored()
    {
        // The recipe schema describes what is stored, so a value computed from another one is left out.
        var node = JsonSerializer.SerializeToNode(new AIChatAdminWidgetSettings { ProfileId = "profile" }, JOptions.Default);

        Assert.False(node!.AsObject().ContainsKey(nameof(AIChatAdminWidgetSettings.IsEnabled)));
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
    public void DisplayMode_IsFloating_WhenSettingsSavedBeforeItExisted()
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
    }
}
