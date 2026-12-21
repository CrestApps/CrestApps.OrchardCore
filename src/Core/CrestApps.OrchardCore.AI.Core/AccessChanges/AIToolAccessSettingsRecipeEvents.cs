using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Entities;
using OrchardCore.Environment.Shell.Scope;
using OrchardCore.Recipes.Events;
using OrchardCore.Recipes.Models;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.AI.Core.AccessChanges;

/// <summary>
/// Records the access changes a recipe's Settings step makes to one group of site settings, such as the tools the MCP
/// server exposes, as the settings editor records them: the settings are read before the step and compared after it.
/// </summary>
/// <typeparam name="TSettings">The settings, stored in the site under the name of the type.</typeparam>
public sealed class AIToolAccessSettingsRecipeEvents<TSettings> : IRecipeEventHandler
    where TSettings : new()
{
    private const string SettingsStepName = "Settings";

    private readonly string _id;
    private readonly string _name;
    private readonly Func<TSettings, IReadOnlyDictionary<string, AIToolAccessSnapshot>> _getAccessSettings;
    private readonly object _key = new();

    /// <summary>
    /// Initializes a new instance of the <see cref="AIToolAccessSettingsRecipeEvents{TSettings}"/> class.
    /// </summary>
    /// <param name="id">The settings' name, as recorded.</param>
    /// <param name="name">The settings' display name, as recorded.</param>
    /// <param name="getAccessSettings">Gets what in the settings decides access, the same snapshot the settings editor records.</param>
    public AIToolAccessSettingsRecipeEvents(string id, string name, Func<TSettings, IReadOnlyDictionary<string, AIToolAccessSnapshot>> getAccessSettings)
    {
        ArgumentException.ThrowIfNullOrEmpty(id);
        ArgumentNullException.ThrowIfNull(getAccessSettings);

        _id = id;
        _name = name;
        _getAccessSettings = getAccessSettings;
    }

    /// <inheritdoc/>
    public Task RecipeExecutingAsync(string executionId, RecipeDescriptor descriptor)
        => Task.CompletedTask;

    /// <inheritdoc/>
    public async Task RecipeStepExecutingAsync(RecipeExecutionContext context)
    {
        if (!SetsTheSettings(context) || ShellScope.Services?.GetService<ISiteService>() is not { } siteService)
        {
            return;
        }

        var site = await siteService.LoadSiteSettingsAsync();

        ShellScope.Set(_key, _getAccessSettings(Read(site)));
    }

    /// <inheritdoc/>
    public async Task RecipeStepExecutedAsync(RecipeExecutionContext context)
    {
        if (!SetsTheSettings(context) ||
            ShellScope.Get<IReadOnlyDictionary<string, AIToolAccessSnapshot>>(_key) is not { } before ||
            ShellScope.Services?.GetService<ISiteService>() is not { } siteService ||
            ShellScope.Services.GetService<AIToolAccessChangeRecorder>() is not { } recorder)
        {
            return;
        }

        ShellScope.Set(_key, null);

        var site = await siteService.LoadSiteSettingsAsync();

        await recorder.ChangedAsync(AIToolAccessSettingsChanges.SettingsResourceType, _id, _name, before, _getAccessSettings(Read(site)));
    }

    /// <inheritdoc/>
    public Task RecipeExecutedAsync(string executionId, RecipeDescriptor descriptor)
        => Task.CompletedTask;

    /// <inheritdoc/>
    public Task ExecutionFailedAsync(string executionId, RecipeDescriptor descriptor)
        => Task.CompletedTask;

    private static TSettings Read(ISite site)
        => site.TryGet<TSettings>(out var settings) ? settings : new TSettings();

    private static bool SetsTheSettings(RecipeExecutionContext context)
        => string.Equals(context?.Name, SettingsStepName, StringComparison.OrdinalIgnoreCase) &&
            context.Step?[typeof(TSettings).Name] is not null;
}
