using CrestApps.Core.AI.Claude.Models;
using CrestApps.Core.AI.Copilot.Models;
using CrestApps.OrchardCore.AI.Chat.Claude;
using CrestApps.OrchardCore.AI.Chat.Claude.Drivers;
using CrestApps.OrchardCore.AI.Chat.Claude.ViewModels;
using CrestApps.OrchardCore.AI.Chat.Copilot;
using CrestApps.OrchardCore.AI.Chat.Copilot.Drivers;
using CrestApps.OrchardCore.AI.Chat.Copilot.ViewModels;
using CrestApps.OrchardCore.AI.Core;
using CrestApps.OrchardCore.Tests.Doubles;
using CrestApps.OrchardCore.Tests.Telephony.Doubles;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http;
using Moq;
using OrchardCore.Environment.Options;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.Tests.Modules.AI.Drivers;

/// <summary>
/// The AI settings page is shared: someone who may change only other settings on it saves it without the Claude and
/// Copilot fields. That must not clear those settings, and a crafted post must not change them.
/// </summary>
public sealed class ProviderSettingsPermissionTests
{
    private const string Address = "https://ai.example.com";

    private readonly HttpContextAccessor _httpContextAccessor = new() { HttpContext = new DefaultHttpContext { User = TestSecurity.User("ana") } };

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ClaudeSettings_AreSaved_OnlyByWhoMayManageThem(bool isAllowed)
    {
        // Arrange
        var settings = new ClaudeSettings { AuthenticationType = ClaudeAuthenticationType.ApiKey, BaseUrl = Address, DefaultModel = "claude", ProtectedApiKey = "stored" };
        var driver = new ClaudeSettingsDisplayDriver(
            _httpContextAccessor,
            isAllowed ? TestSecurity.Granting(ClaudePermissionProvider.ManageClaudeSettings) : TestSecurity.Granting(AIPermissions.ManageAIProfiles),
            SecretServices.Create(new EphemeralDataProtectionProvider()),
            AIEndpointPolicies.PublicHosts,
            null,
            new PassThroughStringLocalizer<ClaudeSettingsDisplayDriver>());

        // Act
        var result = await driver.UpdateAsync(new SiteSettings(), settings, PostedFormUpdateModel.CreateContext(new ClaudeSettingsViewModel()));

        // Assert
        Assert.Equal(isAllowed, result is not null);
        Assert.Equal(isAllowed ? ClaudeAuthenticationType.NotConfigured : ClaudeAuthenticationType.ApiKey, settings.AuthenticationType);
        Assert.Equal(isAllowed ? null : "claude", settings.DefaultModel);
        Assert.Equal(isAllowed ? null : "stored", settings.ProtectedApiKey);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task CopilotSettings_AreSaved_OnlyByWhoMayManageThem(bool isAllowed)
    {
        // Arrange
        var settings = new CopilotSettings { AuthenticationType = CopilotAuthenticationType.ApiKey, BaseUrl = Address, ProtectedApiKey = "stored" };
        var driver = new CopilotSettingsDisplayDriver(
            _httpContextAccessor,
            isAllowed ? TestSecurity.Granting(CopilotPermissionProvider.ManageCopilotSettings) : TestSecurity.Granting(AIPermissions.ManageAIProfiles),
            SecretServices.Create(new EphemeralDataProtectionProvider()),
            AIEndpointPolicies.PublicHosts,
            null,
            Mock.Of<IOptionsUpdateNotifier>(),
            new PassThroughHtmlLocalizer<CopilotSettingsDisplayDriver>(),
            new PassThroughStringLocalizer<CopilotSettingsDisplayDriver>());

        // Act
        var result = await driver.UpdateAsync(new SiteSettings(), settings, PostedFormUpdateModel.CreateContext(new CopilotSettingsViewModel()));

        // Assert
        Assert.Equal(isAllowed, result is not null);
        Assert.Equal(isAllowed ? CopilotAuthenticationType.NotConfigured : CopilotAuthenticationType.ApiKey, settings.AuthenticationType);
    }
}
