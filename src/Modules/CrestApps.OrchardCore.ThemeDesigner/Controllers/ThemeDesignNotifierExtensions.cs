using CrestApps.OrchardCore.ThemeDesigner.Services;
using Microsoft.AspNetCore.Mvc.Localization;
using OrchardCore.DisplayManagement.Notify;

namespace CrestApps.OrchardCore.ThemeDesigner.Controllers;

internal static class ThemeDesignNotifierExtensions
{
    /// <summary>
    /// Tells the user a change was made, or why it wasn't.
    /// </summary>
    public static async Task NotifyAsync(this INotifier notifier, ThemeDesignResult result, LocalizedHtmlString success)
    {
        if (result.Succeeded)
        {
            await notifier.SuccessAsync(success);

            foreach (var warning in result.Warnings)
            {
                await notifier.WarningAsync(new LocalizedHtmlString("{0}", "{0}", false, warning));
            }

            return;
        }

        foreach (var error in result.Errors)
        {
            // The text is localized already, and encoded as an argument.
            await notifier.ErrorAsync(new LocalizedHtmlString("{0}", "{0}", false, error));
        }
    }
}
