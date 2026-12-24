using System.Text.Json.Nodes;
using CrestApps.Core.AI.Claude.Models;
using CrestApps.Core.AI.Copilot.Models;
using CrestApps.OrchardCore.AI.Chat.Claude.Settings;
using CrestApps.OrchardCore.AI.Chat.Copilot.Settings;
using CrestApps.OrchardCore.Tests.Doubles;
using CrestApps.OrchardCore.Tests.Telephony.Doubles;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using OrchardCore.Entities;
using OrchardCore.Environment.Shell.Builders;
using OrchardCore.Environment.Shell.Scope;
using OrchardCore.Modules;
using OrchardCore.Recipes.Events;
using OrchardCore.Recipes.Models;
using OrchardCore.Settings;
using ClaudeStartup = CrestApps.OrchardCore.AI.Chat.Claude.Startup;
using CopilotStartup = CrestApps.OrchardCore.AI.Chat.Copilot.Startup;

namespace CrestApps.OrchardCore.Tests.Modules.AI.Recipes;

/// <summary>
/// A recipe's Settings step that changes the server of the Claude or Copilot settings doesn't take the secret they name
/// along, as the modules register it.
/// </summary>
public sealed class SettingsSecretRecipeEventsTests
{
    private const string SecretName = "Provider.ApiKey";

    [Theory]
    [InlineData("https://proxy.example.com", "https://elsewhere.example.net", false, null)]
    [InlineData("https://proxy.example.com", "https://proxy.example.com/v2", false, SecretName)]
    [InlineData("https://proxy.example.com", null, false, null)]
    [InlineData(null, "https://api.anthropic.com", false, SecretName)]
    [InlineData(null, "https://elsewhere.example.net", false, null)]
    [InlineData("https://proxy.example.com", "https://elsewhere.example.net", true, SecretName)]
    public async Task Claude_KeepsTheSecretOnItsServer(string address, string newAddress, bool isNamedAgain, string expected)
    {
        // Arrange
        var site = CreateSite();
        site.Put(new ClaudeSettings { BaseUrl = address });
        site.Put(new ClaudeSecretSettings { ApiKeySecretName = SecretName });

        // Act
        await RunAsync(new ClaudeStartup(new PassThroughStringLocalizer<ClaudeStartup>()), site, nameof(ClaudeSettings), isNamedAgain ? nameof(ClaudeSecretSettings) : null, () => site.Put(new ClaudeSettings { BaseUrl = newAddress }));

        // Assert
        Assert.Equal(expected, site.GetOrCreate<ClaudeSecretSettings>().ApiKeySecretName);
    }

    [Theory]
    [InlineData("https://proxy.example.com", "https://elsewhere.example.net", null)]
    [InlineData("https://proxy.example.com", "https://proxy.example.com/v2", SecretName)]
    [InlineData(null, "https://elsewhere.example.net", null)]
    public async Task Copilot_KeepsTheSecretOnItsServer_AndTheOneOfTheGitHubApp(string address, string newAddress, string expected)
    {
        // Arrange
        var site = CreateSite();
        site.Put(new CopilotSettings { BaseUrl = address });
        site.Put(new CopilotSecretSettings { ApiKeySecretName = SecretName, ClientSecretSecretName = "GitHub.Secret" });

        // Act
        await RunAsync(new CopilotStartup(new PassThroughStringLocalizer<CopilotStartup>()), site, nameof(CopilotSettings), secretSettingsName: null, () => site.Put(new CopilotSettings { BaseUrl = newAddress }));

        // Assert: the client secret always goes to GitHub.
        Assert.Equal(expected, site.GetOrCreate<CopilotSecretSettings>().ApiKeySecretName);
        Assert.Equal("GitHub.Secret", site.GetOrCreate<CopilotSecretSettings>().ClientSecretSecretName);
    }

    /// <summary>
    /// Verifies that the letter case of the names in the recipe makes no difference: the site finds the settings in any.
    /// </summary>
    [Theory]
    [InlineData("claudesettings", null, null)]
    [InlineData("claudesettings", "CLAUDESECRETSETTINGS", SecretName)]
    public async Task Claude_FindsTheSettingsInAnyLetterCase(string settingsName, string secretSettingsName, string expected)
    {
        // Arrange
        var site = CreateSite();
        site.Put(new ClaudeSettings { BaseUrl = "https://proxy.example.com" });
        site.Put(new ClaudeSecretSettings { ApiKeySecretName = SecretName });

        // Act
        await RunAsync(new ClaudeStartup(new PassThroughStringLocalizer<ClaudeStartup>()), site, settingsName, secretSettingsName, () => site.Put(new ClaudeSettings { BaseUrl = "https://elsewhere.example.net" }));

        // Assert
        Assert.Equal(expected, site.GetOrCreate<ClaudeSecretSettings>().ApiKeySecretName);
    }

    /// <summary>
    /// Verifies that settings that can't be read, whether the step brings them or replaces them, count as another server.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Claude_DoesNotKeepTheSecret_WhenTheSettingsCannotBeRead(bool isUnreadableAfter)
    {
        // Arrange
        var site = CreateSite();
        var unreadable = new JsonObject { [nameof(ClaudeSettings.BaseUrl)] = new JsonObject() };
        site.Put(new ClaudeSecretSettings { ApiKeySecretName = SecretName });

        if (isUnreadableAfter)
        {
            site.Put(new ClaudeSettings { BaseUrl = "https://proxy.example.com" });
        }
        else
        {
            site.Properties[nameof(ClaudeSettings)] = unreadable;
        }

        // Act
        await RunAsync(new ClaudeStartup(new PassThroughStringLocalizer<ClaudeStartup>()), site, nameof(ClaudeSettings), secretSettingsName: null, () =>
        {
            if (isUnreadableAfter)
            {
                site.Properties[nameof(ClaudeSettings)] = unreadable;
            }
            else
            {
                site.Properties[nameof(ClaudeSettings)] = new JsonObject { [nameof(ClaudeSettings.BaseUrl)] = "https://elsewhere.example.net" };
            }
        });

        // Assert
        Assert.Null(site.GetOrCreate<ClaudeSecretSettings>().ApiKeySecretName);
    }

    [Fact]
    public async Task AStepWithoutTheSettings_ChangesNothing()
    {
        // Arrange
        var site = CreateSite();
        site.Put(new ClaudeSettings { BaseUrl = "https://proxy.example.com" });
        site.Put(new ClaudeSecretSettings { ApiKeySecretName = SecretName });

        // Act
        await RunAsync(new ClaudeStartup(new PassThroughStringLocalizer<ClaudeStartup>()), site, "OtherSettings", secretSettingsName: null, () => { });

        // Assert
        Assert.Equal(SecretName, site.GetOrCreate<ClaudeSecretSettings>().ApiKeySecretName);
    }

    // Loaded to be changed, as LoadSiteSettingsAsync returns it: a read-only site remembers the settings it read.
    private static SiteSettings CreateSite()
        => new() { IsReadOnly = false };

    private static async Task RunAsync(StartupBase startup, SiteSettings site, string settingsName, string secretSettingsName, Action runStep)
    {
        var module = new ServiceCollection();
        startup.ConfigureServices(module);
        var siteService = new Mock<ISiteService>();
        siteService.Setup(service => service.LoadSiteSettingsAsync()).ReturnsAsync(site);
        var collection = new ServiceCollection().AddLogging().AddSingleton(siteService.Object);

        foreach (var descriptor in module.Where(descriptor => descriptor.ServiceType == typeof(IRecipeEventHandler)))
        {
            collection.Add(descriptor);
        }

        using var services = collection.BuildServiceProvider();
        var events = Assert.Single(services.GetServices<IRecipeEventHandler>());
        var step = new RecipeExecutionContext { Name = "Settings", Step = new JsonObject { ["name"] = "Settings", [settingsName] = new JsonObject() } };

        if (secretSettingsName is not null)
        {
            step.Step[secretSettingsName] = new JsonObject();
        }

        await new ShellScope(new ShellContext { ServiceProvider = services }).UsingServiceScopeAsync(async _ =>
        {
            await events.RecipeStepExecutingAsync(step);
            runStep();
            await events.RecipeStepExecutedAsync(step);
        });
    }
}
