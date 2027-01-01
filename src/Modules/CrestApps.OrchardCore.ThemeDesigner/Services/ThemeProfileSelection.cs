using CrestApps.Core.Support;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using OrchardCore.Environment.Shell.Scope;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.ThemeDesigner.Services;

/// <summary>
/// Remembers the profile a designer opened as the one they work on. That is saved apart from the page they asked for, which
/// shows also when it can't be saved.
/// </summary>
internal sealed class ThemeProfileSelection
{
    private readonly ILogger _logger;

    public ThemeProfileSelection(ILogger<ThemeProfileSelection> logger)
    {
        _logger = logger;
    }

    /// <summary>
    /// Makes a profile the one the signed-in user works on.
    /// </summary>
    /// <param name="profileId">The identifier of the profile.</param>
    public async Task SelectAsync(string profileId)
    {
        try
        {
            await ShellScope.UsingChildScopeAsync(scope => scope.ServiceProvider.GetRequiredService<IThemeProfileManager>().SelectAsync(profileId));
        }
        catch (Exception exception) when (!exception.IsFatal() && exception is not OperationCanceledException)
        {
            _logger.LogWarning(exception, "The appearance profile '{ProfileId}' was opened, but couldn't be remembered as the one the user works on.", profileId.SanitizeLogValue());
        }
    }
}
