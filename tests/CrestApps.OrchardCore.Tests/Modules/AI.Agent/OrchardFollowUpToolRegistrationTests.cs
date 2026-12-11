using System.Globalization;
using CrestApps.Core.AI.Tooling;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Options;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Tests.Modules.AI.Agent;

/// <summary>
/// The Orchard Core and AI tools of issue 1412 (O1 to O15, C10) are registered by the AI Agent module's feature
/// startups with a title, a description and a category, can be picked on a profile, and ask for approval exactly where
/// the issue marks them [A]: deletes, security changes, sending and what goes live at once.
/// </summary>
public sealed class OrchardFollowUpToolRegistrationTests
{
    public static TheoryData<string, bool> Tools => new()
    {
        // O1
        { "getAIProfileSettings", false },
        { "updateAIProfileSettings", true },
        { "listAIPromptTemplates", false },

        // O3
        { "saveUserCustomSettings", false },
        { "getMySignInMethods", false },

        // O4
        { "getCustomSettings", false },
        { "saveCustomSettings", false },
        { "getTranslationStatistics", false },

        // O5
        { "saveQuery", false },
        { "deleteQuery", true },
        { "runAdHocQuery", false },
        { "resetIndexProfile", false },
        { "updateIndexProfileSettings", false },

        // O6
        { "listThemes", false },
        { "setTheme", true },
        { "listTemplates", false },
        { "getTemplate", false },
        { "saveTemplate", true },
        { "inspectContentItemShapes", false },
        { "listPlacements", false },
        { "savePlacement", true },
        { "saveShortcodeTemplate", true },
        { "arrangeAdminDashboardWidgets", false },

        // O7
        { "listLayers", false },
        { "saveLayer", true },
        { "saveLayerWidget", true },
        { "moveLayerWidget", false },

        // O8
        { "saveAIProviderConnection", true },
        { "deleteAIProviderConnection", true },
        { "cloneAIVoice", true },

        // O9
        { "setAIContactMemory", true },
        { "reanalyzeAIConversation", false },
        { "evaluateAIConversation", false },
        { "simulateAIConversation", true },

        // O10
        { "saveOpenIdApplication", true },
        { "deleteOpenIdApplication", true },
        { "saveOpenIdScope", true },
        { "deleteOpenIdScope", true },
        { "getOpenIdServerSettings", false },
        { "saveOpenIdServerSettings", true },

        // O11
        { "deleteSecret", true },
        { "moveSecretsToStore", true },
        { "migrateCredentialsToSecrets", true },
        { "saveRateLimitPolicy", true },
        { "deleteRateLimitPolicy", true },

        // O12
        { "importDeploymentPackage", true },

        // O13
        { "listDataPipelines", false },
        { "getDataPipeline", false },
        { "saveDataPipelineDraft", false },

        // O14
        { "listMediaProfiles", false },
        { "saveMediaProfile", false },
        { "getMediaStorageOptions", false },
        { "purgeMediaCache", false },

        // O15
        { "saveSitemapIndex", false },
        { "purgeSitemapCache", false },

        // C10
        { "getMyNotificationPreferences", false },
        { "setMyNotificationPreferences", false },
        { "restoreDeletedContentItem", true },
    };

    [Theory]
    [MemberData(nameof(Tools))]
    public void Tool_IsRegisteredWithItsTextsAndApproval(string toolName, bool requiresApproval)
    {
        // Arrange
        var tools = GetTools();

        // Act
        var found = tools.TryGetValue(toolName, out var tool);

        // Assert
        Assert.True(found, $"The tool '{toolName}' is not registered.");
        Assert.Equal(toolName, tool.Name);
        Assert.False(string.IsNullOrWhiteSpace(tool.Title));
        Assert.NotEqual(toolName, tool.Title);
        Assert.False(string.IsNullOrWhiteSpace(tool.Description));
        Assert.False(string.IsNullOrWhiteSpace(tool.Category));
        Assert.True(tool.IsSelectable());
        Assert.Equal(requiresApproval, tool.RequiresApproval);
    }

    [Theory]
    [InlineData(typeof(CrestApps.OrchardCore.AI.Agent.ThemesToolsStartup), "OrchardCore.Themes", "OrchardCore.Deployment")]
    [InlineData(typeof(CrestApps.OrchardCore.AI.Agent.TemplatesToolsStartup), "OrchardCore.Templates", "OrchardCore.Deployment")]
    [InlineData(typeof(CrestApps.OrchardCore.AI.Agent.PlacementsToolsStartup), "OrchardCore.Placements", "OrchardCore.Deployment")]
    [InlineData(typeof(CrestApps.OrchardCore.AI.Agent.LayersToolsStartup), "OrchardCore.Layers", "OrchardCore.Deployment")]
    [InlineData(typeof(CrestApps.OrchardCore.AI.Agent.OpenIdServerSettingsToolsStartup), "OrchardCore.OpenId", "OrchardCore.Deployment")]
    [InlineData(typeof(CrestApps.OrchardCore.AI.Agent.DataPipelinesStepRouteToolsStartup), "OrchardCore.DataPipelines", "OrchardCore.Deployment")]
    [InlineData(typeof(CrestApps.OrchardCore.AI.Agent.MediaProfilesToolsStartup), "OrchardCore.Media", "OrchardCore.Deployment")]
    [InlineData(typeof(CrestApps.OrchardCore.AI.Agent.SitemapIndexToolsStartup), "OrchardCore.Sitemaps", "OrchardCore.Deployment")]
    public void AStepRouteStartup_NeedsItsFeatureAndDeployment(Type startupType, string feature, string deployment)
    {
        // Act
        var required = startupType.GetCustomAttributes(typeof(RequireFeaturesAttribute), inherit: false)
            .Cast<RequireFeaturesAttribute>()
            .SelectMany(attribute => attribute.RequiredFeatureNames)
            .ToArray();

        // Assert: the deployment step that reads the records, and the recipe step that writes them, need both.
        Assert.Contains(feature, required);
        Assert.Contains(deployment, required);
        Assert.NotEmpty(GetTools(startupType));
    }

    private static IReadOnlyDictionary<string, AIToolDefinitionEntry> GetTools(Type startupType = null)
    {
        var services = new ServiceCollection();

        foreach (var type in typeof(CrestApps.OrchardCore.AI.Agent.Startup).Assembly.GetTypes()
            .Where(type => typeof(StartupBase).IsAssignableFrom(type) && !type.IsAbstract)
            .Where(type => startupType is null || type == startupType))
        {
            var constructor = type.GetConstructors().Single();
            var arguments = constructor.GetParameters()
                .Select(parameter => Activator.CreateInstance(typeof(PassThroughLocalizer<>).MakeGenericType(parameter.ParameterType.GetGenericArguments()[0])))
                .ToArray();

            ((StartupBase)constructor.Invoke(arguments)).ConfigureServices(services);
        }

        using var provider = services.BuildServiceProvider();

        return provider.GetRequiredService<IOptions<AIToolDefinitionOptions>>().Value.Tools;
    }

    private sealed class PassThroughLocalizer<T> : IStringLocalizer<T>
    {
        public LocalizedString this[string name]
            => new(name, name);

        public LocalizedString this[string name, params object[] arguments]
            => new(name, string.Format(CultureInfo.InvariantCulture, name, arguments));

        public IEnumerable<LocalizedString> GetAllStrings(bool includeParentCultures)
            => [];
    }
}
