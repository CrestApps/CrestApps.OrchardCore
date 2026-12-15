using CrestApps.OrchardCore.MailingLists.Core.Services;
using CrestApps.OrchardCore.MailingLists.Models;
using CrestApps.OrchardCore.YesSql.Core.Upgrades;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Environment.Shell.Scope;
using OrchardCore.Recipes.Events;
using OrchardCore.Recipes.Models;

namespace CrestApps.OrchardCore.MailingLists.Recipes;

/// <summary>
/// Keeps the addresses members already have the new way when a recipe's Settings step sets how the proof of consent keeps
/// addresses, as the settings editor does (<see cref="MailingListConsentAddressesStep"/>). Recipe event handlers outlive
/// the scope of a step, so the step's own services are read from the shell scope it runs in.
/// </summary>
internal sealed class MailingListConsentSettingsRecipeEvents : IRecipeEventHandler
{
    private const string SettingsStepName = "Settings";

    private readonly Func<IServiceProvider> _stepServices;

    /// <summary>
    /// Initializes a new instance of the <see cref="MailingListConsentSettingsRecipeEvents"/> class.
    /// </summary>
    public MailingListConsentSettingsRecipeEvents()
        : this(() => ShellScope.Services)
    {
    }

    internal MailingListConsentSettingsRecipeEvents(Func<IServiceProvider> stepServices)
    {
        _stepServices = stepServices;
    }

    /// <inheritdoc/>
    public Task RecipeExecutingAsync(string executionId, RecipeDescriptor descriptor)
        => Task.CompletedTask;

    /// <inheritdoc/>
    public Task RecipeStepExecutingAsync(RecipeExecutionContext context)
        => Task.CompletedTask;

    /// <inheritdoc/>
    public async Task RecipeStepExecutedAsync(RecipeExecutionContext context)
    {
        if (!string.Equals(context?.Name, SettingsStepName, StringComparison.OrdinalIgnoreCase)
            || context.Step?[nameof(MailingListConsentSettings)] is null
            || _stepServices()?.GetService<ResumableSteps>() is not { } steps)
        {
            return;
        }

        // Running the step when the mode didn't change leaves every address as it is.
        await steps.RequestAsync(MailingListConsentAddressesStep.StepName);
    }

    /// <inheritdoc/>
    public Task RecipeExecutedAsync(string executionId, RecipeDescriptor descriptor)
        => Task.CompletedTask;

    /// <inheritdoc/>
    public Task ExecutionFailedAsync(string executionId, RecipeDescriptor descriptor)
        => Task.CompletedTask;
}
