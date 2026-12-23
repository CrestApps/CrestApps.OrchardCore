using System.Text.Json;
using CrestApps.OrchardCore.Core.Recipes;
using CrestApps.OrchardCore.Core.Security;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using OrchardCore.Entities;
using OrchardCore.Environment.Shell.Scope;
using OrchardCore.Recipes.Events;
using OrchardCore.Recipes.Models;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.AI.Core.Services;

/// <summary>
/// Keeps the Orchard Core secret a group of site settings names with the server it was chosen for. A recipe's Settings step
/// replaces the settings that hold the address, and with them a stored key, but the names of the secrets are settings of
/// their own that the step leaves alone. When the step changes the server without bringing those too, the name is removed.
/// </summary>
/// <typeparam name="TSettings">The settings that hold the address.</typeparam>
/// <typeparam name="TSecretSettings">The settings that hold the name of the secret.</typeparam>
public sealed class SettingsSecretRecipeEvents<TSettings, TSecretSettings> : IRecipeEventHandler
    where TSettings : new()
    where TSecretSettings : new()
{
    private readonly Func<TSettings, string> _getAddress;
    private readonly Func<TSecretSettings, bool> _removeName;
    private readonly object _key = new();

    /// <summary>
    /// Initializes a new instance of the <see cref="SettingsSecretRecipeEvents{TSettings, TSecretSettings}"/> class.
    /// </summary>
    /// <param name="getAddress">Gets the address the secret is sent to.</param>
    /// <param name="removeName">Removes the name of the secret, and returns whether there was one.</param>
    public SettingsSecretRecipeEvents(Func<TSettings, string> getAddress, Func<TSecretSettings, bool> removeName)
    {
        ArgumentNullException.ThrowIfNull(getAddress);
        ArgumentNullException.ThrowIfNull(removeName);

        _getAddress = getAddress;
        _removeName = removeName;
    }

    /// <inheritdoc/>
    public Task RecipeExecutingAsync(string executionId, RecipeDescriptor descriptor)
        => Task.CompletedTask;

    /// <inheritdoc/>
    public async Task RecipeStepExecutingAsync(RecipeExecutionContext context)
    {
        if (!MovesTheSettings(context) || ShellScope.Services?.GetService<ISiteService>() is not { } siteService)
        {
            return;
        }

        ShellScope.Set(_key, GetAddress(await siteService.LoadSiteSettingsAsync()));
    }

    /// <inheritdoc/>
    public async Task RecipeStepExecutedAsync(RecipeExecutionContext context)
    {
        if (!MovesTheSettings(context) ||
            ShellScope.Get<StoredAddress>(_key) is not { } before ||
            ShellScope.Services?.GetService<ISiteService>() is not { } siteService)
        {
            return;
        }

        ShellScope.Set(_key, null);

        var site = await siteService.LoadSiteSettingsAsync();

        var after = GetAddress(site);

        // Settings that can't be read may name any server, before the step or after it.
        var moved = !before.IsReadable || !after.IsReadable || CredentialDestination.IsAnotherServer(before.Address, after.Address);

        if (!moved ||
            !site.TryGet<TSecretSettings>(out var secretSettings) ||
            !_removeName(secretSettings))
        {
            return;
        }

        site.Put(secretSettings);

        await siteService.UpdateSiteSettingsAsync(site);

        ShellScope.Services.GetService<ILogger<SettingsSecretRecipeEvents<TSettings, TSecretSettings>>>()?.LogWarning(
            "The recipe '{RecipeName}' moved {SettingsName} to another server without naming their secret again. They no longer use the secret, because a credential is only sent where it was entered for. Choose it again on the settings page.",
            context.RecipeDescriptor?.Name,
            typeof(TSettings).Name);
    }

    /// <inheritdoc/>
    public Task RecipeExecutedAsync(string executionId, RecipeDescriptor descriptor)
        => Task.CompletedTask;

    /// <inheritdoc/>
    public Task ExecutionFailedAsync(string executionId, RecipeDescriptor descriptor)
        => Task.CompletedTask;

    private StoredAddress GetAddress(ISite site)
    {
        try
        {
            return new StoredAddress(_getAddress(site.TryGet<TSettings>(out var settings) ? settings : new TSettings()), IsReadable: true);
        }
        catch (Exception ex) when (ex is JsonException or NotSupportedException or InvalidOperationException)
        {
            // A recipe brought a value of the wrong type. Orchard Core only logs an exception of an event handler, which
            // would leave the secret with whatever server the settings get next.
            return new StoredAddress(null, IsReadable: false);
        }
    }

    // A step that brings the names too has chosen them for the new server.
    private static bool MovesTheSettings(RecipeExecutionContext context)
        => context.GetSettings(typeof(TSettings).Name) is not null &&
            context.GetSettings(typeof(TSecretSettings).Name) is null;

    private sealed record StoredAddress(string Address, bool IsReadable);
}

/// <summary>
/// Registers <see cref="SettingsSecretRecipeEvents{TSettings, TSecretSettings}"/>.
/// </summary>
public static class SettingsSecretRecipeEventsExtensions
{
    /// <summary>
    /// Keeps the secret a group of site settings names with its server when a recipe's Settings step moves the settings.
    /// </summary>
    /// <typeparam name="TSettings">The settings that hold the address.</typeparam>
    /// <typeparam name="TSecretSettings">The settings that hold the name of the secret.</typeparam>
    /// <param name="services">The services.</param>
    /// <param name="getAddress">Gets the address the secret is sent to.</param>
    /// <param name="removeName">Removes the name of the secret, and returns whether there was one.</param>
    /// <returns>The services.</returns>
    public static IServiceCollection AddSettingsSecretRecipeEvents<TSettings, TSecretSettings>(
        this IServiceCollection services,
        Func<TSettings, string> getAddress,
        Func<TSecretSettings, bool> removeName)
        where TSettings : new()
        where TSecretSettings : new()
    {
        ArgumentNullException.ThrowIfNull(services);

        // One instance, so the address read before a step is found after it.
        var events = new SettingsSecretRecipeEvents<TSettings, TSecretSettings>(getAddress, removeName);

        return services.AddTransient<IRecipeEventHandler>(_ => events);
    }
}
